using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.PageConfig;
using ACLPlugins.Core.Foundation.PageConfig.Services;
using ACLPlugins.Core.PageConfig;
using ACLPlugins.Data;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.PageConfig.Pages
{
    /// <summary>
    /// 页面配置汇总。声明来自各业务页的 UsePageConfig，这里只显示，不新增、不修改、不删除。
    /// 改值走业务页自己的「页面配置」。
    /// </summary>
    public class PageConfigPageView : PageView<global::ACL.SharedEntities.PageConfig.PageConfig>
    {
        protected override void OnGlobal()
        {
            View.DomainName("页面业务配置");
            View.ShowAuditProperties();

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddExportCommand();
            });
        }

        protected override void OnQuery()
        {
            View.ColumnDefinitions("1fr", "1fr", "1fr", "1fr");
            View.BindProperty(p => p.PageCode).Header("页面标识").GridRow(1).GridColumn(1).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.ConfigKey).Header("配置项键").GridRow(1).GridColumn(2).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.ConfigName).Header("配置项名称").GridRow(1).GridColumn(3).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.ConfigType).Header("配置类型").GridRow(1).GridColumn(4).AsDropdown<PageConfigType>();
            View.BindProperty(p => p.OrgId).Header("组织工厂").GridRow(2).GridColumn(1).SearchLike();
            View.BindProperty(p => p.IsActive).Header("是否启用").GridRow(2).GridColumn(2).AsDropdown().Options(("true", "是"), ("false", "否"));
        }

        protected override void OnList()
        {
            View.OrderBy(p => p.PageCode).OrderBy(p => p.ConfigKey);
            View.BindProperty(p => p.PageCode).Header("页面标识").Readonly().MergeCells();
            View.BindProperty(p => p.ConfigKey).Header("配置项键").Readonly();
            View.BindProperty(p => p.ConfigName).Header("配置项名称").Readonly();
            View.BindProperty(p => p.ConfigType).Header("配置类型").AsDropdown<PageConfigType>().Readonly();
            View.BindProperty(p => p.ConfigValue).Header("当前配置值").Readonly();
            View.BindProperty(p => p.DefaultValue).Header("默认值").Readonly();
            View.BindProperty(p => p.OrgId).Header("组织工厂").Readonly();
            View.BindProperty(p => p.IsActive).Header("是否启用").AsCheckbox().Readonly();
            View.BindProperty(p => p.Description).Header("业务说明").Readonly();
            View.BindProperty(p => p.UpdatedAt).Header("修改时间").Readonly();
            View.BindProperty(p => p.UpdatedBy).Header("修改人").Readonly();
        }

        /// <summary>声明盖上当前组织已保存的值。还没保存的项显示默认值。</summary>
        protected override async Task<List<global::ACL.SharedEntities.PageConfig.PageConfig>?> FetchDataAsync(string? filter, IServiceProvider sp)
        {
            var saved = await DB<global::ACL.SharedEntities.PageConfig.PageConfig>().GetListAsync();
            var org = OrgScope.OrGlobal(sp.GetService<ICurrentUserService>()?.OrgId);
            var rows = PageConfigSummary.Compose(PageConfigRegistry.EnumerateDefinitions(), saved, org);
            return PageConfigSummary.Filter(rows, filter);
        }
    }
}
