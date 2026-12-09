using System.Collections.Generic;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.TestSupport;
using SqlSugar;
using Xunit;

namespace ACLPlugins.Core.Rbac.Tests.Dialect
{
    /// <summary>踢下线要在每种库上换掉 SecurityStamp（SQL Server 曾把 Guid.ToString("N") 译成非法的 FORMAT(uniqueidentifier)）。</summary>
    public abstract class OrgSessionKickerDialectTests : MultiDbTestBase
    {
        protected OrgSessionKickerDialectTests(DbType kind) : base(kind) { }

        private sealed class NoopCache : IPermissionCacheInvalidator
        {
            public Task InvalidateUsersAsync(IEnumerable<long> userIds) => Task.CompletedTask;
            public Task InvalidateGroupMembersAsync(long groupId) => Task.CompletedTask;
            public void InvalidateAll() { }
        }

        [SkippableFact]
        public async Task Kick_Replaces_Security_Stamp_Per_User()
        {
            Db.CodeFirst.InitTables<SysUser>();
            Db.Insertable(new SysUser { Id = 11, UserCode = "u11", UserName = "张三", SecurityStamp = "old" }).ExecuteCommand();
            Db.Insertable(new SysUser { Id = 12, UserCode = "u12", UserName = "李四", SecurityStamp = "old" }).ExecuteCommand();

            await OrgSessionKicker.KickUsersAsync(Db, new NoopCache(), new long[] { 11, 12 });

            var stamps = Db.Queryable<SysUser>().OrderBy(u => u.Id).Select(u => u.SecurityStamp).ToList();
            Assert.All(stamps, s => Assert.Matches("^[0-9a-f]{32}$", s));
            Assert.NotEqual(stamps[0], stamps[1]);
        }
    }

    public class OrgSessionKickerDialectTests_Sqlite() : OrgSessionKickerDialectTests(DbType.Sqlite);
    public class OrgSessionKickerDialectTests_SqlServer() : OrgSessionKickerDialectTests(DbType.SqlServer);
    public class OrgSessionKickerDialectTests_MySql() : OrgSessionKickerDialectTests(DbType.MySql);
    public class OrgSessionKickerDialectTests_Postgres() : OrgSessionKickerDialectTests(DbType.PostgreSQL);
    public class OrgSessionKickerDialectTests_Oracle() : OrgSessionKickerDialectTests(DbType.Oracle);
}
