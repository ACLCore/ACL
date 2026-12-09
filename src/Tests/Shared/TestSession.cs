using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ACLPlugins.TestSupport;

/// <summary>
/// 测试默认用户会话（普通登录用户，默认组织/企业为 <c>T1</c>/<c>E1</c>）。
/// 需测试系统级行为时应显式使用 <see cref="System"/> 开启系统会话。
/// </summary>
public sealed class TestSession : ICurrentUserService, ICurrentPrincipalAccessor
{
    public const string DefaultOrg = "T1";
    public const string DefaultEnterprise = "E1";

    public TestSession(string? org = DefaultOrg, string? enterprise = DefaultEnterprise, string userId = "test-user")
    {
        Org = org;
        Enterprise = enterprise;
        UserId = userId;
    }

    public string? Org { get; set; }
    public string? Enterprise { get; set; }
    public string UserId { get; }
    public string UserName => UserId;
    public bool IsAdmin { get; set; }
    public string? OrgId => Org;
    public string? EnterpriseId => Enterprise;

    public ClaimsPrincipal? Principal
    {
        get
        {
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, UserId), new(ClaimTypes.Name, UserId) };
            if (!string.IsNullOrEmpty(Org)) claims.Add(new Claim(JwtAuthDefaults.OrgIdClaim, Org));
            if (!string.IsNullOrEmpty(Enterprise)) claims.Add(new Claim(JwtAuthDefaults.EnterpriseIdClaim, Enterprise));
            return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        }
    }

    public Task<bool> HasPermissionAsync(string permissionCode) => Task.FromResult(true);
    public Task<HashSet<string>> GetGrantedPermissionsAsync() => Task.FromResult(new HashSet<string>());
    public void InvalidatePermissions(string? userId = null) { }

    public TestSession Copy() => new(Org, Enterprise, UserId) { IsAdmin = IsAdmin };

    /// <summary>显式系统会话（DataAuthContext.LoadAll）。只给真在测系统级行为的代码用；必须写原因（进审计日志）。</summary>
    public static IDisposable System(string reason) => DataAuthContext.LoadAll(reason);
}

public static class TestSessionServiceCollectionExtensions
{
    /// <summary>
    /// 注册测试会话（默认普通用户 T1/E1），覆盖已有的 ICurrentUserService / ICurrentPrincipalAccessor。
    /// 单例 <see cref="TestSession"/> 是模板：每个作用域在创建时复制一份，所以先改模板再建作用域，
    /// 就得到一个“以那个用户登录”的请求（数据库客户端的过滤器和仓储的会话一致）。
    /// </summary>
    public static IServiceCollection AddTestSession(this IServiceCollection services, TestSession? session = null)
    {
        session ??= new TestSession();
        services.RemoveAll<ICurrentUserService>();
        services.RemoveAll<ICurrentPrincipalAccessor>();
        services.RemoveAll<TestSession>();
        services.AddSingleton(session);
        services.AddScoped<ScopedTestSession>(sp => new ScopedTestSession(sp.GetRequiredService<TestSession>().Copy()));
        services.AddScoped<ICurrentUserService>(sp => sp.GetRequiredService<ScopedTestSession>().Session);
        services.AddScoped<ICurrentPrincipalAccessor>(sp => sp.GetRequiredService<ScopedTestSession>().Session);
        return services;
    }

    /// <summary>以指定组织/企业的用户开一个新作用域（一次“请求”）。</summary>
    public static IServiceScope CreateSessionScope(this IServiceProvider provider, string? org, string? enterprise)
    {
        var template = provider.GetRequiredService<TestSession>();
        var (o, e) = (template.Org, template.Enterprise);
        template.Org = org;
        template.Enterprise = enterprise;
        try
        {
            var scope = provider.CreateScope();
            // 作用域里的会话是创建时复制的，必须在模板改回去之前取出来
            scope.ServiceProvider.GetRequiredService<ScopedTestSession>();
            return scope;
        }
        finally { (template.Org, template.Enterprise) = (o, e); }
    }

    public sealed class ScopedTestSession
    {
        public ScopedTestSession(TestSession session) => Session = session;
        public TestSession Session { get; }
    }
}
