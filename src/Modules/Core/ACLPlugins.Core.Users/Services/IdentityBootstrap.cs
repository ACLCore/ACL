using System;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ACLPlugins.Core.Users.Services.Identity;
using ACLPlugins.Data;
using ACLPlugins.Core.Framework;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>
    /// 空库或没有启用中的超级管理员时，创建/提升 bootstrap 账号，避免失败关闭后无法进入系统。
    /// 不会跳过密码校验。
    /// </summary>
    internal static class IdentityBootstrap
    {
        public static async Task EnsureAdminAsync(IServiceProvider services)
        {
            // 启动时初始化管理员，没有当前用户：显式全量写
            using var loadAll = ACLPlugins.Security.DataAuthContext.LoadAll("启动时初始化管理员，没有当前用户：显式全量写");
            using var scope = services.CreateScope();
            var sp = scope.ServiceProvider;
            var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("IdentityBootstrap")
                ?? NullLogger.Instance;

            var users = sp.GetService<UserManager<SysUser>>();
            var db = sp.GetService<ISqlSugarClient>();
            if (users == null || db == null)
            {
                logger.LogWarning("[Identity] 跳过管理员引导：UserManager 或数据库未注册");
                return;
            }

            var configuration = sp.GetService<IConfiguration>();

            // 插入 SysUser / SysRole 时 SqlSugar 会读它们的懒加载子列表，子表必须先在；
            // 用户组的表归权限模块（Order 3），它在本模块之后才建表。
            new SqlSugarDbContext(db).InitTables(
                typeof(SysUser),
                typeof(SysRole),
                typeof(SysRoleOrg),
                typeof(SysUserOrgRole),
                typeof(SysUserOrgScope),
                typeof(SysUserGroup),
                typeof(SysUserGroupScope),
                typeof(SysUserLogin),
                typeof(SysUserToken),
                typeof(SysUserOrg),
                typeof(SysUserGroupMember),
                typeof(SysUserGroupRole),
                typeof(SysOrg),
                typeof(SysPermGrant),
                typeof(SysLoginLog),
                typeof(SysUserPasswordHistory),
                typeof(Taxonomy),
                typeof(TaxonomyTerm));

            if (await db.Queryable<SysUser>().AnyAsync(u => u.IsAdmin && u.IsEnabled))
            {
                var existingAdmin = await db.Queryable<SysUser>().FirstAsync(u => u.IsAdmin && u.IsEnabled);
                if (existingAdmin != null)
                {
                    await EnsureAdminRoleAsync(sp, existingAdmin.Id);
                    await EnsureDefaultOrgAsync(db, configuration, existingAdmin.Id, logger);
                }
                return;
            }

            var userCode = configuration?["Bootstrap:AdminUser"]?.Trim();
            if (string.IsNullOrWhiteSpace(userCode)) userCode = "acl";
            var password = configuration?["Bootstrap:AdminPassword"];
            if (string.IsNullOrWhiteSpace(password))
            {
                // 不再回退到写死的默认口令，避免无意中带着公开的弱口令上线。
                throw new ACLPlugins.Abstractions.FatalStartupException(
                    "库里没有启用中的管理员，且未配置 Bootstrap:AdminPassword。" +
                    "请在 appsettings.json 或环境变量 Bootstrap__AdminPassword 里设置初始管理员密码后重新启动。");
            }

            var existing = await users.FindByNameAsync(userCode);
            if (existing != null)
            {
                // 同名普通账号不自动提权：它的密码不是这里配置的，提权等于把超级管理员交给不确定的人。
                throw new ACLPlugins.Abstractions.FatalStartupException(
                    $"库里没有启用中的管理员，但已存在同名的非管理员账号 {userCode}，为安全起见不会自动把它提升为管理员。" +
                    "请删除或改名该账号，或者把 Bootstrap:AdminUser 改成一个不存在的账号后重新启动。");
            }

            // 初始管理员密码也走密码策略；不合规就不建，避免上线就带一个弱口令管理员。
            var policy = sp.GetService(typeof(Security.IPasswordPolicyProvider)) is Security.IPasswordPolicyProvider provider
                ? await provider.GetAsync()
                : Security.PasswordPolicy.Default;
            var weak = policy.Validate(password);
            if (weak != null)
            {
                // 库里没有可用的管理员，继续启动也没人能登录，所以直接让 Host 启动失败。
                throw new ACLPlugins.Abstractions.FatalStartupException(
                    $"库里没有启用中的管理员，按 Bootstrap:AdminPassword 新建管理员 {userCode} 失败：{weak}。" +
                    "请把 appsettings.json 里的 Bootstrap:AdminPassword（或环境变量 Bootstrap__AdminPassword）改成符合“登录安全”设置的密码后重新启动。");
            }

            var admin = new SysUser
            {
                UserCode = userCode,
                UserName = "系统管理员",
                IsAdmin = true,
                IsEnabled = true
            };

            var created = await users.CreateAsync(admin, password);
            if (!created.Succeeded)
            {
                var errors = string.Join("; ", created.Errors.Select(e => e.Description));
                throw new ACLPlugins.Abstractions.FatalStartupException(
                    $"库里没有启用中的管理员，新建管理员 {userCode} 失败：{errors}。请按提示修改 Bootstrap:AdminUser / Bootstrap:AdminPassword 后重新启动。");
            }

            var adminId = admin.Id != 0 ? admin.Id : (await users.FindByNameAsync(userCode))?.Id ?? 0;
            await EnsureAdminRoleAsync(sp, adminId);
            await EnsureDefaultOrgAsync(db, configuration, adminId, logger);
            logger.LogWarning("[Identity] 已创建超级管理员 {UserCode}。请尽快登录并修改密码。", userCode);
        }

        private static async Task EnsureDefaultOrgAsync(
            ISqlSugarClient db,
            IConfiguration? configuration,
            long adminUserId,
            ILogger logger)
        {
            if (string.Equals(configuration?["Bootstrap:SeedDefaultOrg"], "false", StringComparison.OrdinalIgnoreCase))
                return;

            var orgCode = configuration?["Bootstrap:DefaultOrgCode"]?.Trim();
            if (string.IsNullOrWhiteSpace(orgCode)) orgCode = "DEFAULT";
            var orgName = configuration?["Bootstrap:DefaultOrgName"]?.Trim();
            if (string.IsNullOrWhiteSpace(orgName)) orgName = "默认组织";

            // 仅当库里尚无任何组织时创建默认组织，避免干扰已有正规多组织架构的库。
            var createdDefault = false;
            if (!await db.Queryable<SysOrg>().AnyAsync(o => !o.IsDeleted))
            {
                var orgId = EntityRuntime.NextLongId();
                var defaultOrg = new SysOrg
                {
                    Id = orgId,
                    OrgCode = orgCode,
                    OrgName = orgName,
                    OrgType = OrgType.Company,
                    ParentId = 0,
                    IdPath = $"/{orgId}/",
                    SortOrder = 0,
                    IsEnabled = true,
                    IsLoginOrg = true,
                    Description = "系统初始化默认组织"
                };
                await db.Insertable(defaultOrg).ExecuteCommandAsync();
                createdDefault = true;
                logger.LogInformation("[Identity] 已初始化默认组织 {OrgCode}（{OrgName}）。", orgCode, orgName);
            }

            if (adminUserId == 0) return;

            var hasAnyMembership = await db.Queryable<SysUserOrg>()
                .AnyAsync(x => x.UserId == adminUserId && !x.IsDeleted);
            if (!hasAnyMembership)
            {
                var targetOrg = createdDefault
                    ? orgCode
                    : (await db.Queryable<SysOrg>()
                        .Where(o => o.OrgCode == orgCode && o.IsEnabled && o.IsLoginOrg && !o.IsDeleted)
                        .Select(o => o.OrgCode)
                        .FirstAsync());
                if (!string.IsNullOrWhiteSpace(targetOrg))
                {
                    await db.Insertable(new SysUserOrg
                    {
                        Id = EntityRuntime.NextLongId(),
                        UserId = adminUserId,
                        OrgId = targetOrg,
                        IsDefault = true,
                        IsOrgAdmin = true
                    }).ExecuteCommandAsync();
                }
            }
        }

        private static async Task EnsureAdminRoleAsync(IServiceProvider sp, long userId)
        {
            if (userId == 0) return;

            var db = sp.GetRequiredService<ISqlSugarClient>();
            var roles = sp.GetRequiredService<IRepository<SysRole>>();

            var role = await db.Queryable<SysRole>()
                .Where(r => r.RoleCode == "Administrators" && !r.IsDeleted
                    && SqlFunc.Subqueryable<SysRoleOrg>().Where(scope => scope.RoleId == r.Id
                        && scope.OrgId == IHasOrg.Global && !scope.IsDeleted).Any())
                .FirstAsync();
            if (role == null)
            {
                role = new SysRole
                {
                    RoleCode = "Administrators",
                    RoleName = "超级管理员",
                    IsAdmin = true,
                    IsEnabled = true
                };
                await roles.InsertAsync(role);
            }
            else if (!role.IsAdmin || !role.IsEnabled)
            {
                role.IsAdmin = true;
                role.IsEnabled = true;
                await roles.UpdateAsync(role);
            }

            if (!await db.Queryable<SysRoleOrg>().AnyAsync(x => x.RoleId == role.Id && x.OrgId == IHasOrg.Global && !x.IsDeleted))
                await db.Insertable(new SysRoleOrg { Id = EntityRuntime.NextLongId(), RoleId = role.Id, OrgId = IHasOrg.Global }).ExecuteCommandAsync();
        }
    }
}
