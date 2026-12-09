using ACLPlugins.Abstractions.Security;
using System.Security.Claims;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Tests.Review
{
    /// <summary>
    /// 外部审查第 5 项：一次请求内的权限判断应基于请求级授权快照。
    /// 第一次判断建快照（少量 SQL），同一请求内后续判断不再查库。
    /// 一个 <see cref="CurrentUserService"/> 实例对应一个请求作用域。
    /// </summary>
    public class RequestAuthorizationSnapshotTests : RbacTestBase
    {
        private const int FirstCheckSqlBound = 7;

        private sealed class FixedPrincipal(ClaimsPrincipal principal) : ICurrentPrincipalAccessor
        {
            public ClaimsPrincipal? Principal { get; } = principal;
        }

        [Fact]
        public async Task RepeatedPermissionChecks_InOneRequest_HitDatabaseOnlyForTheFirst()
        {
            var userId = NewId();
            await Db.Insertable(new SysUser { Id = userId, UserCode = "snap_user", UserName = "snap_user", IsEnabled = true, SecurityStamp = "stamp-1" })
                .ExecuteCommandAsync();
            var roleId = await SeedRoleAsync("R_SNAP", ViewA, ViewB);
            await AssignDirectRoleAsync(userId, roleId);

            var identity = new ClaimsIdentity(new[]
            {
                new Claim("UserCode", "snap_user"),
                new Claim("SecurityStamp", "stamp-1"),
                new Claim(JwtAuthDefaults.OrgIdClaim, "TEST"),
            }, authenticationType: "Test");
            var request = new CurrentUserService(Db, new FixedPrincipal(new ClaimsPrincipal(identity)));

            var sqlCount = 0;
            Db.Aop.OnLogExecuting = (_, _) => Interlocked.Increment(ref sqlCount);
            try
            {
                Assert.True(await request.HasPermissionAsync(ViewA));
                var firstCheckSql = Volatile.Read(ref sqlCount);

                Interlocked.Exchange(ref sqlCount, 0);
                Assert.True(await request.HasPermissionAsync(ViewB));
                Assert.False(await request.HasPermissionAsync(AddA));
                Assert.True(await request.HasPermissionAsync(ViewA));
                var laterChecksSql = Volatile.Read(ref sqlCount);

                Assert.True(laterChecksSql == 0,
                    $"同一请求内后续 3 次权限判断应走请求级授权快照、0 条 SQL，实际执行了 {laterChecksSql} 条（首次 {firstCheckSql} 条）");
                Assert.True(firstCheckSql <= FirstCheckSqlBound,
                    $"首次权限判断建快照应不超过 {FirstCheckSqlBound} 条 SQL，实际 {firstCheckSql} 条");
            }
            finally
            {
                Db.Aop.OnLogExecuting = null;
            }
        }
    }
}
