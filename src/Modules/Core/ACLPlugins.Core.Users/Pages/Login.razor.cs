using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace ACLPlugins.Core.Users.Pages;

public partial class Login
{
    private string userCode = "";
    private bool isLoading = false;
    private string? errorMessage = null;
    private string? successMessage = null;
    /// <summary>密码过期 / 管理员要求改密时切到改密表单。</summary>
    private bool _changePasswordMode = false;
    private DotNetObjectReference<Login>? dotNetRef;
    private bool _disposed;
    private LoginClientInfo? clientInfo;
    private bool _showDemoAccounts;

    protected override void OnInitialized()
    {
        // 验收账号卡片只在开发环境显示
        var env = (Microsoft.Extensions.Hosting.IHostEnvironment?)Services.GetService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>()
                  ?? Services.GetService<Microsoft.Extensions.Hosting.IHostEnvironment>();
        _showDemoAccounts = env != null && Microsoft.Extensions.Hosting.HostEnvironmentEnvExtensions.IsDevelopment(env);

        // 登录日志用：客户端 IP 与 UA。Blazor Server 下取连接建立时的那次请求。
        var http = Services.GetService<Microsoft.AspNetCore.Http.IHttpContextAccessor>()?.HttpContext;
        if (http != null)
        {
            clientInfo = new LoginClientInfo
            {
                Ip = http.Connection.RemoteIpAddress?.ToString(),
                UserAgent = http.Request.Headers.UserAgent.ToString()
            };
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            if (_disposed) return;
            dotNetRef = DotNetObjectReference.Create(this);
            try
            {
                await JS.InvokeVoidAsync("AclLoginCrypto.init", dotNetRef);
            }
            catch (JSDisconnectedException)
            {
                // 浏览器离开或 Blazor 连接断开后，不再向失效的页面发送初始化请求。
                Logger.LogDebug("登录页初始化期间浏览器连接已断开。");
            }
            catch (OperationCanceledException) when (_disposed)
            {
                // 页面已销毁，等待中的 JS 调用取消属于正常生命周期。
            }
            catch (OperationCanceledException ex)
            {
                Logger.LogWarning(ex, "登录页 JavaScript 初始化未在等待时间内完成。");
                errorMessage = UiText.T("登录页面初始化超时，请刷新页面后重试。");
                await InvokeAsync(StateHasChanged);
            }
        }
    }

    private bool _enableRegistration = false;
    private bool _enableResetPassword = true;

    private static bool IsEnglish =>
        System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    private void ToggleLanguage()
    {
        var nextCulture = IsEnglish ? "zh-CN" : "en-US";
        var relative = "/" + Navigation.ToBaseRelativePath(Navigation.Uri).TrimStart('/');
        var url = $"/culture/set?culture={Uri.EscapeDataString(nextCulture)}&redirectUri={Uri.EscapeDataString(relative)}";
        Navigation.NavigateTo(url, forceLoad: true);
    }

    private void ShowForgotTip()
    {
        errorMessage = UiText.T("请联系系统管理员或安全专员重置企业密码。");
    }

    private void ShowRegisterTip()
    {
        errorMessage = UiText.T("自助注册功能已开启：请向组织管理员申请开通专属业务岗位工号。");
    }

    [JSInvokable]
    public void SetUserCode(string code)
    {
        userCode = code;
        errorMessage = null;
        StateHasChanged();
    }

    [JSInvokable]
    public void SetErrorMessage(string msg)
    {
        const string cryptoPrefix = "客户端加密异常: ";
        const string verifyInitPrefix = "安全验证初始化失败，请重试 (";
        if (msg.StartsWith(cryptoPrefix, StringComparison.Ordinal))
            errorMessage = UiText.T("客户端加密异常: {0}", msg[cryptoPrefix.Length..]);
        else if (msg.StartsWith(verifyInitPrefix, StringComparison.Ordinal))
            errorMessage = UiText.T("安全验证初始化失败，请重试") + " (" + msg[verifyInitPrefix.Length..];
        else
            errorMessage = UiText.T(msg);
        isLoading = false;
        StateHasChanged();
    }

    [JSInvokable]
    public void SetLoadingState(bool loading)
    {
        isLoading = loading;
        if (loading)
        {
            errorMessage = null;
            successMessage = null;
        }
        StateHasChanged();
    }

    private void ExitChangePasswordMode()
    {
        _changePasswordMode = false;
        errorMessage = null;
        successMessage = null;
    }

    public class ChallengeDto
    {
        public string PublicKey { get; set; } = string.Empty;
        public string SessionId { get; set; } = string.Empty;
    }

    [JSInvokable]
    public Task<ChallengeDto> GetChallengeAsync(string user)
    {
        isLoading = true;
        errorMessage = null;
        StateHasChanged();

        var (pubKey, sessionId) = AuthService.GenerateChallenge(user);
        return Task.FromResult(new ChallengeDto
        {
            PublicKey = pubKey,
            SessionId = sessionId
        });
    }

    /// <summary>
    /// 前端将密码在 DOM/内存中加密后，直接调用此 C# 方法完成登录认证 (无 HTTP POST API)
    /// </summary>
    [JSInvokable]
    public async Task SubmitEncryptedLoginAsync(string user, string cipherPassword, string sessionId)
    {
        try
        {
            // C# 内存直调核心服务：解密、时效防重放、哈希比对、签发 Token
            var loginResult = await AuthService.LoginAsync(
                user,
                cipherPassword,
                sessionId,
                "web_pc_chrome",
                clientInfo
            );

            if (loginResult.IsSuccess && loginResult.Data != null)
            {
                var token = loginResult.Data.AccessToken;
                await JS.InvokeVoidAsync("localStorage.setItem", ACLPlugins.Abstractions.Security.KnownStorageKeys.AccessToken, token);
                await JS.InvokeVoidAsync("localStorage.setItem", ACLPlugins.Abstractions.Security.KnownStorageKeys.UserName, user);
                await JS.InvokeVoidAsync("localStorage.setItem", ACLPlugins.Abstractions.Security.KnownStorageKeys.CurrentOrgId, loginResult.Data.CurrentOrgId ?? "");
                await JS.InvokeVoidAsync("localStorage.setItem", ACLPlugins.Abstractions.Security.KnownStorageKeys.CurrentEnterpriseId, loginResult.Data.CurrentEnterpriseId ?? "");
                await JS.InvokeVoidAsync("localStorage.setItem", ACLPlugins.Abstractions.Security.KnownStorageKeys.OrgIds, System.Text.Json.JsonSerializer.Serialize(loginResult.Data.OrgIds ?? new List<string>()));
                await JS.InvokeVoidAsync("localStorage.removeItem", ACLPlugins.Abstractions.Security.KnownStorageKeys.CurrentOrgName);
                await JS.InvokeAsync<bool>("AclLoginCrypto.setSessionCookie", token);

                Navigation.NavigateTo("/", forceLoad: true);
            }
            else
            {
                errorMessage = string.IsNullOrWhiteSpace(loginResult.ErrorMessage)
                    ? UiText.T("登录失败，请核对账号密码")
                    : loginResult.ErrorMessage;

                // 密码正确但必须先改密（过期 / 管理员重置）：切到改密表单，账号带过去
                if (loginResult.ErrorCode == KnownErrorCodes.PasswordMustChange
                    || loginResult.ErrorCode == KnownErrorCodes.PasswordExpired)
                {
                    userCode = user;
                    _changePasswordMode = true;
                }
            }
        }
        catch (Exception ex)
        {
            errorMessage = UiText.T("安全认证异常: {0}", ex.Message);
        }
        finally
        {
            isLoading = false;
            StateHasChanged();
        }
    }

    /// <summary>
    /// 改密表单提交：原/新密码密文 + 同一份挑战凭证。成功后切回登录表单，让用户用新密码登录。
    /// </summary>
    [JSInvokable]
    public async Task SubmitChangePasswordAsync(string user, string cipherOldPassword, string cipherNewPassword, string sessionId)
    {
        try
        {
            var result = await AuthService.ChangePasswordAtLoginAsync(user, cipherOldPassword, cipherNewPassword, sessionId, clientInfo);
            if (result.IsSuccess)
            {
                _changePasswordMode = false;
                errorMessage = null;
                successMessage = UiText.T("密码已修改，请使用新密码登录");
            }
            else
            {
                errorMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
                    ? UiText.T("修改密码失败")
                    : result.ErrorMessage;
                // 被锁定后改密表单没有意义，回到登录页等待解锁
                if (result.ErrorCode == KnownErrorCodes.UserLocked)
                {
                    _changePasswordMode = false;
                }
            }
        }
        catch (Exception ex)
        {
            errorMessage = UiText.T("修改密码异常: {0}", ex.Message);
        }
        finally
        {
            isLoading = false;
            StateHasChanged();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        dotNetRef?.Dispose();
        dotNetRef = null;
    }
}
