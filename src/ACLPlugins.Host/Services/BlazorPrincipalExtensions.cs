using ACLPlugins.Runtime.Security;
using ACLPlugins.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace ACLPlugins.Host.Services;

public static class BlazorPrincipalExtensions
{
    /// <summary>
    /// 注册 Blazor 页面会话的认证主体访问器，使组件与插件服务在无 HttpContext 时能通过 <see cref="ServerAuthenticationStateProvider"/> 获取登录用户。
    /// 身份来自页面会话建立时的首个 HTTP 请求，登录态须写入 Cookie。
    /// </summary>
    public static IServiceCollection AddBlazorPrincipalAccessor(this IServiceCollection services)
    {
        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, ServerAuthenticationStateProvider>();
        // 每次页面会话入站活动是一次授权操作：快照不跨操作
        services.AddScoped<CircuitHandler, AuthorizationOperationCircuitHandler>();

        // 覆盖 AddAclRuntime 里那份仅看 HttpContext 的实现（同类型后注册者胜出）
        services.AddScoped<ICurrentPrincipalAccessor>(sp =>
        {
            var accessor = new CurrentPrincipalAccessor(sp.GetService<IHttpContextAccessor>());
            accessor.SetFallback(() =>
            {
                try
                {
                    var state = sp.GetService<AuthenticationStateProvider>()?.GetAuthenticationStateAsync();
                    // 页面会话建立时已置好，拿到的是已完成的 Task；未完成即尚无身份，不阻塞等待。
                    return state is { IsCompletedSuccessfully: true } ? state.Result.User : null;
                }
                catch (InvalidOperationException)
                {
                    // 后台任务、匿名 Webhook 没有 Blazor 页面会话，不能问 AuthenticationStateProvider。
                    return null;
                }
            });
            return accessor;
        });

        return services;
    }
}
