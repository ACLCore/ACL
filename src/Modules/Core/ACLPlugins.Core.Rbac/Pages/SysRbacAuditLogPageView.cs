using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 授权变更审计（只读）。只由服务写入；页面不提供新增/修改/删除，网关直接调用也会被拒绝。
    /// </summary>
    public class SysRbacAuditLogPageView : PageView<SysRbacAuditLog>
    {
        protected override void OnGlobal()
        {
            View.DomainName("授权变更审计");

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddExportCommand();
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.ChangeType).Header("变更类型").AsDropdown();
            View.BindProperty(p => p.TargetName).Header("对象").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.TargetCode).Header("对象编码").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.SubjectName).Header("变更项").SearchLike();
            View.BindProperty(p => p.SubjectCode).Header("变更项编码").SearchLike();
            View.BindProperty(p => p.OperatorId).Header("操作人");
            View.BindProperty(p => p.OccurredAt).Header("变更时间").SearchDateTimeRange();
        }

        protected override void OnList()
        {
            View.OrderByDescending(p => p.OccurredAt);
            View.BindProperty(p => p.OccurredAt).Header("变更时间").AsDateTime().Readonly();
            View.BindProperty(p => p.ChangeType).Header("变更类型").AsDropdown().Readonly();
            View.BindProperty(p => p.Operation).Header("操作").AsDropdown().Readonly();
            View.BindProperty(p => p.TargetName).Header("对象").Readonly();
            View.BindProperty(p => p.TargetCode).Header("对象编码").Readonly();
            View.BindProperty(p => p.SubjectName).Header("变更项").Readonly();
            View.BindProperty(p => p.SubjectCode).Header("变更项编码").Readonly();
            View.BindProperty(p => p.OperatorName).Header("操作人").Readonly();
            View.BindProperty(p => p.OperatorId).Header("操作人账号").Readonly();
            View.BindProperty(p => p.BatchId).Header("批次").Readonly();
        }

        /// <summary>名称列加入之前写的历史行没有名称快照，显示时按 Id 取当前名称补上（不回写，审计行仍只追加）。</summary>
        protected override Task OnFetchedAsync(IReadOnlyList<SysRbacAuditLog> items, IServiceProvider sp)
            => RbacNameLookup.FillMissingAuditNamesAsync(sp.GetRequiredService<ISqlSugarClient>(), items.ToList());
    }
}
