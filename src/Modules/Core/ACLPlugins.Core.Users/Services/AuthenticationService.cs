using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Core.Users.Services.Identity;
using ACLPlugins.Core.Users.Services.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services
{
    public class AuthenticationService : IAuthenticationService
    {
        private readonly UserManager<SysUser> _userManager;
        private readonly IJwtTokenService _jwtService;
        private readonly CryptoChallengeService _challengeService;
        private readonly ISqlSugarClient _db;

        private readonly IPasswordPolicyProvider _policies;
        private readonly IReadOnlyList<IExternalLoginProvider> _externalProviders;
        private readonly IReadOnlyList<ILoginEventHandler> _loginHandlers;
        private readonly ILogger _logger;
        private readonly IUserService? _users;

        public AuthenticationService(
            UserManager<SysUser> userManager,
            IJwtTokenService jwtService,
            CryptoChallengeService challengeService,
            ISqlSugarClient db,
            IPasswordPolicyProvider? policies = null,
            IEnumerable<IExternalLoginProvider>? externalProviders = null,
            IEnumerable<ILoginEventHandler>? loginHandlers = null,
            ILogger<AuthenticationService>? logger = null,
            IUserService? users = null)
        {
            _userManager = userManager;
            _jwtService = jwtService;
            _challengeService = challengeService;
            _db = db;
            _policies = policies ?? new StaticPasswordPolicyProvider();
            _externalProviders = externalProviders?.ToList() ?? new List<IExternalLoginProvider>();
            _loginHandlers = loginHandlers?.ToList() ?? new List<ILoginEventHandler>();
            _logger = (ILogger?)logger ?? NullLogger.Instance;
            _users = users;
        }

        public (string PublicKeySpki, string EncryptedSessionId) GenerateChallenge(string userName)
        {
            return _challengeService.GenerateChallenge(userName);
        }

        private static readonly Assembly OwnerAssembly = typeof(AuthenticationService).Assembly;

        public async Task<ApiResponse<AuthLoginResult>> LoginAsync(string userCode, string password, string? encryptedSessionId, string? deviceId = null, LoginClientInfo? client = null)
        {
            // 登录时还没有当前用户，但要写失败次数、锁定、令牌：显式按系统代码全量写（仓储在无用户时默认拒绝）。
            using var loadAll = ACLPlugins.Security.DataAuthContext.LoadAll("登录时还没有当前用户，但要写失败次数、锁定、令牌：显式按系统代码全量写（仓储在无用户时默认拒绝）。");
            var context = new LoginContext
            {
                UserCode = (userCode ?? string.Empty).Trim(),
                ClientIp = client?.Ip,
                UserAgent = client?.UserAgent
            };
            ApiResponse<AuthLoginResult> result;
            string? rawFailReason;
            try
            {
                (result, rawFailReason) = await LoginCoreAsync(context, password, encryptedSessionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Auth] 用户 {UserCode} 登录异常", context.UserCode);
                await RaiseAsync("LoggingInFailed", h => h.LoggingInFailedAsync(context, KnownErrorCodes.ServerError, "服务器错误"));
                throw;
            }

            if (result.IsSuccess)
                await RaiseAsync("LoggedIn", h => h.LoggedInAsync(context));
            else
                await RaiseAsync("LoggingInFailed", h => h.LoggingInFailedAsync(context, result.ErrorCode ?? string.Empty, rawFailReason ?? result.ErrorMessage ?? string.Empty));
            return result;
        }

        private ApiResponse<T> DecryptFailure<T>(string clientMessage, Exception? detail, string? userCode)
        {
            if (detail != null)
                _logger.LogWarning(detail, "[Auth] 用户 {UserCode} 密码解密失败", userCode);
            return ApiResponse<T>.FailureLocalized(OwnerAssembly, clientMessage, KnownErrorCodes.DecryptFailed);
        }

        /// <summary>挨个通知登录事件处理器。处理器出错只记警告，不影响登录结果。</summary>
        private async Task RaiseAsync(string eventName, Func<ILoginEventHandler, Task> invoke)
        {
            foreach (var handler in _loginHandlers)
            {
                try
                {
                    await invoke(handler);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[Auth] 登录事件处理器 {Handler}.{Event} 出错", handler.GetType().Name, eventName);
                }
            }
        }

        /// <summary>
        /// 按已启用的外部提供方逐个尝试：把输入转成绑定键，在 SysUserLogin 里找已绑定的用户。
        /// 只认已绑定的账号，不自动建用户；都没匹配上就走本地密码。
        /// </summary>
        private async Task<(IExternalLoginProvider? Provider, string ProviderKey, long UserId)> ResolveExternalAsync(string input)
        {
            foreach (var provider in _externalProviders)
            {
                if (!await provider.IsEnabledAsync()) continue;
                var key = await provider.NormalizeAccountAsync(input);
                if (string.IsNullOrEmpty(key)) continue;
                var name = provider.Name;
                var login = await _db.Queryable<SysUserLogin>().FirstAsync(l => l.LoginProvider == name && l.ProviderKey == key);
                if (login != null) return (provider, key, login.UserId);
            }
            return (null, string.Empty, 0);
        }

        private async Task<(ApiResponse<AuthLoginResult> Response, string? RawFailReason)> LoginCoreAsync(LoginContext context, string password, string? encryptedSessionId)
        {
            var userCode = context.UserCode;
            if (string.IsNullOrWhiteSpace(userCode) || string.IsNullOrEmpty(password))
            {
                return LoginFailure("用户账号和密码不能为空", KnownErrorCodes.InvalidInput);
            }

            if (!string.IsNullOrEmpty(encryptedSessionId))
            {
                var (decSuccess, plainPassword, decError) = _challengeService.DecryptPassword(password, encryptedSessionId, userCode, out var decDetail);
                if (!decSuccess)
                {
                    return (DecryptFailure<AuthLoginResult>(decError, decDetail, userCode), decError);
                }
                password = plainPassword;
                // 密文非空不代表明文非空：解密后再查一次，空密码不能拿去做 LDAP 绑定（会变成匿名绑定）。
                if (string.IsNullOrEmpty(password))
                {
                    return LoginFailure("用户账号和密码不能为空", KnownErrorCodes.InvalidInput);
                }
            }

            var policy = await _policies.GetAsync();

            // 输入的账号绑定了某个已启用的外部提供方：走外部认证；否则走本地密码。
            var (external, providerKey, externalUserId) = await ResolveExternalAsync(userCode);
            SysUser? user;
            var boundWithoutProvider = false;
            if (external != null)
            {
                context.Provider = external.Name;
                user = await _userManager.FindByIdAsync(externalUserId.ToString());
            }
            else
            {
                user = await _userManager.FindByNameAsync(userCode);
                // 输入的是系统账号，但这个用户绑定了外部登录：只能走外部认证，不再校验本地密码，
                // 否则外部一停用（或插件没部署、参数读不到）就能用本地密码绕过。应急时由管理员解绑。
                if (user != null)
                {
                    bool bound;
                    (external, providerKey, bound) = await ResolveBoundProviderAsync(user.Id);
                    if (external != null) context.Provider = external.Name;
                    boundWithoutProvider = bound && external == null;
                }
            }
            context.UserId = user?.Id;
            context.UserName = user?.UserName;

            await RaiseAsync("LoggingIn", h => h.LoggingInAsync(context));

            if (user == null || user.IsDeleted)
            {
                // 与密码错误同样的提示和错误码，不暴露账号是否存在；真实原因只进登录日志。
                context.Detail = user == null ? "账号不存在" : "账号已删除";
                return InvalidCredentials();
            }

            if (!user.IsEnabled)
            {
                return LoginFailure("该账号已被禁用，请联系管理员", KnownErrorCodes.UserDisabled);
            }

            if (user.ExpireTime.HasValue && DateTime.UtcNow > user.ExpireTime.Value)
            {
                return LoginFailure("该账号已于 {0} 到期，已被系统停用", KnownErrorCodes.UserExpired,
                    user.ExpireTime.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }

            if (await _userManager.IsLockedOutAsync(user))
            {
                await RaiseAsync("IsLockedOut", h => h.IsLockedOutAsync(context));
                var lockoutEnd = await _userManager.GetLockoutEndDateAsync(user);
                var waitMinutes = lockoutEnd.HasValue
                    ? Math.Max(1, (int)(lockoutEnd.Value - DateTimeOffset.UtcNow).TotalMinutes + 1)
                    : policy.LockoutMinutes;
                return LoginFailure("密码连续输错过多，账号已被安全锁定，请在 {0} 分钟后重试", KnownErrorCodes.UserLocked, waitMinutes);
            }

            if (string.IsNullOrEmpty(user.SecurityStamp))
            {
                await _userManager.UpdateSecurityStampAsync(user);
            }

            if (external != null)
            {
                var ext = await external.AuthenticateAsync(providerKey, password);
                context.Detail = ext.Detail;
                switch (ext.Status)
                {
                    case ExternalLoginStatus.Success:
                        break;
                    case ExternalLoginStatus.Locked:
                        // 外部锁定与密码对错无关，可以单独提示；由外部系统管锁定，不再累加本地失败次数。
                        await RaiseAsync("IsLockedOut", h => h.IsLockedOutAsync(context));
                        return LoginFailure("域账号已被锁定，请稍后重试或联系管理员", KnownErrorCodes.UserLocked);
                    case ExternalLoginStatus.AccountUnusable:
                        // 停用/过期/须改密：一般只在密码正确时返回。提示与密码错误完全一样，但不计本地锁定，
                        // 否则密码对了、只是域账号停用的人会被本地锁住。
                        return InvalidCredentials();
                    case ExternalLoginStatus.Unavailable:
                        // 连不上 / TLS 失败 / 配置错误：是环境问题，不计失败次数。
                        _logger.LogWarning("[Auth] 外部登录 {Provider} 未完成：{Key} {Detail}", external.Name, providerKey, ext.Detail);
                        return LoginFailure("域认证服务暂不可用，请稍后重试或联系管理员", KnownErrorCodes.AuthProviderUnavailable);
                    default:
                        // 密码错（52e）：计入本地锁定。细节只进登录日志。
                        return await FailPasswordAsync(context, user, policy);
                }
            }
            else if (boundWithoutProvider)
            {
                // 绑定了外部登录，但对应提供方没部署或没启用：通用提示，不计失败次数。
                context.Detail = "已绑定外部登录，但对应提供方未部署或未启用";
                _logger.LogWarning("[Auth] 用户 {UserCode} 绑定了外部登录，但没有启用的提供方，已拒绝本地密码登录", user.UserCode);
                return InvalidCredentials();
            }
            else
            {
                if (!await _userManager.CheckPasswordAsync(user, password))
                {
                    return await FailPasswordAsync(context, user, policy);
                }

                if (policy.IsExpired(user, DateTime.UtcNow))
                {
                    return LoginFailure("密码已过期，请先修改密码", KnownErrorCodes.PasswordExpired);
                }

                if (user.MustChangePassword)
                {
                    return LoginFailure("管理员已重置密码，请先修改密码后再登录", KnownErrorCodes.PasswordMustChange);
                }
            }

            await _userManager.ResetAccessFailedCountAsync(user);

            var orgIds = await UserOrgLookup.ListOrgIdsAsync(_db, user.Id);
            var currentOrgId = await UserOrgLookup.ResolveLoginOrgIdAsync(_db, user.Id) ?? string.Empty;
            if (string.IsNullOrEmpty(currentOrgId) && !user.IsAdmin)
                return LoginFailure("没有可用的登录组织，请联系管理员配置组织授权。", KnownErrorCodes.Forbidden);
            var currentEnterpriseId = await UserOrgLookup.ResolveEnterpriseIdAsync(_db, currentOrgId) ?? string.Empty;
            var roles = await UserOrganizationRoles.CodesAsync(_db, user.Id, currentOrgId);
            var token = _jwtService.GenerateToken(user, roles, currentOrgId, currentEnterpriseId);
            var refreshToken = await RefreshSessionService.IssueAsync(_db, user, currentOrgId);

            return (ApiResponse<AuthLoginResult>.Success(new AuthLoginResult
            {
                AccessToken = token,
                RefreshToken = refreshToken,
                Token = token,
                User = new AuthUserInfo
                {
                    Id = user.Id.ToString(),
                    UserCode = user.UserCode,
                    UserName = user.UserName,
                    Email = user.Email ?? string.Empty,
                    IsAdmin = user.IsAdmin
                },
                Roles = roles.ToList(),
                CurrentOrgId = currentOrgId,
                CurrentEnterpriseId = currentEnterpriseId,
                OrgIds = orgIds
            }), null);
        }

        public async Task<ApiResponse<bool>> ChangePasswordAtLoginAsync(string userCode, string cipherOldPassword, string cipherNewPassword, string encryptedSessionId, LoginClientInfo? client = null)
        {
            // 与登录相同：此时还没有当前用户，失败次数、锁定、密码历史都要按系统代码全量写。
            using var loadAll = ACLPlugins.Security.DataAuthContext.LoadAll("与登录相同：此时还没有当前用户，失败次数、锁定、密码历史都要按系统代码全量写。");
            var code = (userCode ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(cipherOldPassword) || string.IsNullOrEmpty(cipherNewPassword) || string.IsNullOrEmpty(encryptedSessionId))
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "账号、原密码和新密码均不能为空", KnownErrorCodes.InvalidInput);
            }

            if (_users == null)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "用户服务不可用，无法修改密码", KnownErrorCodes.ServerError);
            }

            // 同一份挑战凭证解两段密文：DecryptPassword 无状态，私钥在凭证里，有效期内可重复使用。
            var (okOld, oldPassword, errOld) = _challengeService.DecryptPassword(cipherOldPassword, encryptedSessionId, code, out var oldDetail);
            if (!okOld) return DecryptFailure<bool>(errOld, oldDetail, code);
            var (okNew, newPassword, errNew) = _challengeService.DecryptPassword(cipherNewPassword, encryptedSessionId, code, out var newDetail);
            if (!okNew) return DecryptFailure<bool>(errNew, newDetail, code);
            if (string.IsNullOrEmpty(oldPassword) || string.IsNullOrEmpty(newPassword))
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "账号、原密码和新密码均不能为空", KnownErrorCodes.InvalidInput);
            }

            var context = new LoginContext { UserCode = code, ClientIp = client?.Ip, UserAgent = client?.UserAgent };
            var policy = await _policies.GetAsync();

            var user = await _userManager.FindByNameAsync(code);
            context.UserId = user?.Id;
            context.UserName = user?.UserName;
            if (user == null || user.IsDeleted)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, InvalidCredentialsMessage, KnownErrorCodes.InvalidPassword);
            }

            if (!user.IsEnabled)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "该账号已被禁用，请联系管理员", KnownErrorCodes.UserDisabled);
            }

            if (user.ExpireTime.HasValue && DateTime.UtcNow > user.ExpireTime.Value)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "该账号已于 {0} 到期，已被系统停用", KnownErrorCodes.UserExpired,
                    user.ExpireTime.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }

            if (await _userManager.IsLockedOutAsync(user))
            {
                var lockoutEnd = await _userManager.GetLockoutEndDateAsync(user);
                var waitMinutes = lockoutEnd.HasValue
                    ? Math.Max(1, (int)(lockoutEnd.Value - DateTimeOffset.UtcNow).TotalMinutes + 1)
                    : policy.LockoutMinutes;
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "密码连续输错过多，账号已被安全锁定，请在 {0} 分钟后重试", KnownErrorCodes.UserLocked, waitMinutes);
            }

            // 绑定了外部登录（如 AD）的账号，密码在外部系统，这里不能改。
            var (_, _, bound) = await ResolveBoundProviderAsync(user.Id);
            if (bound)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "该账号使用域账号登录，请在域内修改密码", KnownErrorCodes.InvalidInput);
            }

            if (!await _userManager.CheckPasswordAsync(user, oldPassword))
            {
                var (failed, _) = await FailPasswordAsync(context, user, policy);
                return ApiResponse<bool>.Failure(failed.ErrorMessage, failed.ErrorCode);
            }

            // 复杂度、历史、清“下次登录必须改密”、轮换安全戳都在 UserService 里统一做。
            var changed = await _users.ChangePasswordAsync(user.UserCode, oldPassword, newPassword);
            if (!changed.IsSuccess)
            {
                return ApiResponse<bool>.Failure(changed.ErrorMessage, changed.ErrorCode);
            }

            var fresh = await _userManager.FindByIdAsync(user.Id.ToString());
            if (fresh != null)
            {
                await _userManager.ResetAccessFailedCountAsync(fresh);
            }

            _logger.LogInformation("[Auth] 用户 {UserCode} 在登录页完成了强制改密", user.UserCode);
            return ApiResponse<bool>.Success(true);
        }

        /// <summary>
        /// 密码错：在这里按本次读到的策略计数，不走事件，处理器出错也绕不过锁定。
        /// 不改 <c>UserManager.Options.Lockout</c>：那是全局共享的，并发登录时会互相覆盖。
        /// </summary>
        private async Task<(ApiResponse<AuthLoginResult> Response, string RawFailReason)> FailPasswordAsync(LoginContext context, SysUser user, PasswordPolicy policy)
        {
            var max = Math.Max(1, policy.LockoutMaxFailedAttempts);
            user.AccessFailedCount += 1;
            var locked = user.AccessFailedCount >= max;
            if (locked)
            {
                user.LockoutUntil = DateTime.UtcNow.AddMinutes(policy.LockoutMinutes);
                user.AccessFailedCount = 0;
            }
            var saved = await _userManager.UpdateAsync(user);
            if (!saved.Succeeded)
            {
                _logger.LogError("[Auth] 保存用户 {UserCode} 的失败次数/锁定时间失败：{Errors}", user.UserCode,
                    string.Join("; ", saved.Errors.Select(e => e.Description)));
            }

            if (locked)
            {
                await RaiseAsync("IsLockedOut", h => h.IsLockedOutAsync(context));
                return LoginFailure("密码连续错误达到 {0} 次，账号已被安全锁定 {1} 分钟！", KnownErrorCodes.UserLocked, max, policy.LockoutMinutes);
            }

            return InvalidCredentials();
        }

        /// <summary>
        /// 账号不存在、密码错、外部账号停用/过期：对外只有这一种提示，也不带剩余次数，
        /// 否则能从提示差异里推出账号是否存在、密码对不对。
        /// </summary>
        public const string InvalidCredentialsMessage = "账号或密码错误";

        private static (ApiResponse<AuthLoginResult> Response, string RawFailReason) InvalidCredentials()
            => LoginFailure(InvalidCredentialsMessage, KnownErrorCodes.InvalidPassword);

        /// <summary>
        /// 返回对客户端按当前界面语言翻译的响应，同时保留中文原文用于登录审计日志。
        /// </summary>
        private static (ApiResponse<AuthLoginResult> Response, string RawFailReason) LoginFailure(string template, string errorCode, params object?[] args)
        {
            var raw = args.Length == 0 ? template : string.Format(CultureInfo.InvariantCulture, template, args);
            return (ApiResponse<AuthLoginResult>.FailureLocalized(OwnerAssembly, template, errorCode, args), raw);
        }

        /// <summary>该用户绑定的、当前已启用的外部提供方（取第一个）；Bound 表示是否有任何外部登录绑定。</summary>
        private async Task<(IExternalLoginProvider? Provider, string ProviderKey, bool Bound)> ResolveBoundProviderAsync(long userId)
        {
            var logins = await _db.Queryable<SysUserLogin>().Where(l => l.UserId == userId).ToListAsync();
            if (logins.Count == 0) return (null, string.Empty, false);
            foreach (var provider in _externalProviders)
            {
                if (!await provider.IsEnabledAsync()) continue;
                var login = logins.FirstOrDefault(l => string.Equals(l.LoginProvider, provider.Name, StringComparison.OrdinalIgnoreCase));
                if (login != null) return (provider, login.ProviderKey, true);
            }
            return (null, string.Empty, true);
        }
    }
}
