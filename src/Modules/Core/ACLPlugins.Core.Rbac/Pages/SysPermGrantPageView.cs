using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 角色权限授予页面视图。列表用 TreeGrid，和「组织管理」「层级明细」同一套。
    /// 审计与缓存失效见 <see cref="Services.RbacReactionsMiddleware"/>。
    /// </summary>
    public class SysPermGrantPageView : PageView<SysPermGrant>
    {
        private static readonly Regex RoleIdFilter = new(
            @"\bRoleId\s+eq\s+""?(\d+)""?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        protected override void OnGlobal()
        {
            View.DomainName("角色权限配置");

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCommand("GrantPermissions", "分配权限")
                       .HasIcon("fluent:shield-lock-16-regular")
                       .WithCommandJs("/_content/ACLPlugins.Core.Rbac/commands/GrantPermissionsCommand.js?v=7");
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.PermissionCode).Header("权限编码").Readonly();
        }

        protected override void OnList()
        {
            // 扁平父子行 → vxe transform。展开三角在序号列，名称用目录里的叫法。
            View.UseTreeGrid(x => x.TreeParentId, cfg =>
            {
                cfg.ExpandAll = true;
                cfg.Line = true;
            });
            View.BindProperty(p => p.NodeTitle).Header("权限编码名").Readonly().Sortable(false);
            View.BindProperty(p => p.PermissionCode).Header("权限编码").Readonly().Sortable(false);
            View.BindProperty(p => p.NodeKind).Header("类型").Readonly().Sortable(false);
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.RoleId).Header("角色 ID").Readonly();
            View.BindProperty(p => p.PermissionCode).Header("权限编码").Readonly();
        }

        /// <summary>按角色取出授权，再收成模块 → 页面 → 操作。没有角色条件时仍走默认平铺查询。</summary>
        protected override async Task<List<SysPermGrant>?> FetchDataAsync(string? filter, IServiceProvider sp)
        {
            if (!RoleIdFilter.IsMatch(filter ?? string.Empty)) return null;
            var roleId = long.Parse(RoleIdFilter.Match(filter!).Groups[1].Value);
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var grants = await db.Queryable<SysPermGrant>().Where(g => g.RoleId == roleId).ToListAsync();
            var catalog = sp.GetService<IPermissionCatalog>();
            var tree = catalog == null ? null : await catalog.GetTreeAsync();
            return GrantedPermissionTreeRows.Build(roleId, grants, tree);
        }
    }
}
