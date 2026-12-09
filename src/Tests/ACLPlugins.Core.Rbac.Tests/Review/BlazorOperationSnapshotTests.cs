using ACLPlugins.Abstractions.Security;
using System.Reflection;
using System.Security.Claims;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Tests.Review
{
    /// <summary>
    /// 验证 Blazor 页面会话按操作边界（<c>AuthorizationOperation.Begin()</c>）构建授权快照：每次操作开始校验一次安全戳，操作内复用快照。
    /// 跨节点安全戳变更直接写库验证，不依赖本进程失效通知。
    /// </summary>
    public class BlazorOperationSnapshotTests : RbacTestBase
    {
        private const string BoundaryType = "ACLPlugins.Abstractions.Security.AuthorizationOperation";
        private const int OperationSqlBound = 7;

        private sealed class FixedPrincipal(ClaimsPrincipal principal) : ICurrentPrincipalAccessor
        {
            public ClaimsPrincipal? Principal { get; } = principal;
        }

        private static IDisposable BeginOperation()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType(BoundaryType, throwOnError: false))
                .FirstOrDefault(t => t != null);
            var begin = type?.GetMethod("Begin", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes);
            return begin?.Invoke(null, null) as IDisposable ?? new NoBoundary();
        }

        private sealed class NoBoundary : IDisposable { public void Dispose() { } }

        private async Task<CurrentUserService> CircuitForNewUserAsync(string code)
        {
            var userId = NewId();
            await Db.Insertable(new SysUser { Id = userId, UserCode = code, UserName = code, IsEnabled = true, SecurityStamp = "stamp-1" })
                .ExecuteCommandAsync();
            var roleId = await SeedRoleAsync("R_" + code.ToUpperInvariant(), ViewA, ViewB);
            await AssignDirectRoleAsync(userId, roleId);
            var identity = new ClaimsIdentity(new[]
            {
                new Claim("UserCode", code),
                new Claim("SecurityStamp", "stamp-1"),
                new Claim(JwtAuthDefaults.OrgIdClaim, "TEST"),
            }, authenticationType: "Test");
            // 一个实例 = 一个页面会话作用域，跨多次操作存活
            return new CurrentUserService(Db, new FixedPrincipal(new ClaimsPrincipal(identity)));
        }

        [Fact]
        public async Task Circuit_NextOperation_IsRejected_Immediately_After_CrossNode_StampRotation()
        {
            var circuit = await CircuitForNewUserAsync("blz_user");

            using (BeginOperation())
            {
                Assert.True(await circuit.HasPermissionAsync(ViewA), "第一次操作应被允许");
            }

            // 另一节点改密/强制下线：直接写库，本进程收不到任何失效通知
            await Db.Updateable<SysUser>()
                .SetColumns(u => new SysUser { SecurityStamp = "stamp-2" })
                .Where(u => u.UserCode == "blz_user")
                .ExecuteCommandAsync();

            using (BeginOperation())
            {
                Assert.False(await circuit.HasPermissionAsync(ViewA),
                    "电路的下一次操作必须在开始时重新校验安全戳并立即拒绝；现在沿用了旧快照（最长 30 秒窗口）仍判为有权限");
            }
        }

        [Fact]
        public async Task OneOperation_ManyChecks_ReuseOneSnapshot()
        {
            var circuit = await CircuitForNewUserAsync("blz_reuse");

            // 先跑一次操作，让缓存等预热状态和真实页面会话一致
            using (BeginOperation())
                Assert.True(await circuit.HasPermissionAsync(ViewA));

            var sql = new List<string>();
            Db.Aop.OnLogExecuting = (s, _) => { lock (sql) sql.Add(s); };
            try
            {
                using (BeginOperation())
                {
                    Assert.True(await circuit.HasPermissionAsync(ViewA));
                    Assert.True(await circuit.HasPermissionAsync(ViewB));
                    Assert.False(await circuit.HasPermissionAsync(AddA));
                    Assert.True(await circuit.HasPermissionAsync(ViewA));
                    Assert.True(await circuit.HasPermissionAsync(ViewB));
                    Assert.True(await circuit.ValidateSecurityStampAsync());
                }
            }
            finally { Db.Aop.OnLogExecuting = null; }

            var userReads = sql.Count(s => s.Contains("SYS_USER", StringComparison.OrdinalIgnoreCase)
                && !s.Contains("SYS_USER_", StringComparison.OrdinalIgnoreCase));
            Assert.True(userReads <= 1, $"一次操作内用户行（安全戳）只应读 1 次，实际 {userReads} 次");
            Assert.True(sql.Count <= OperationSqlBound, $"一次操作内总 SQL 应不超过 {OperationSqlBound} 条，实际 {sql.Count} 条");
        }
    }
}
