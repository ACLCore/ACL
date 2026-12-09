using System;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 组织管理：公司 / 工厂 / 部门一棵树。左侧点节点，列表显示该节点及全部下级。
    /// 选中一行后，下方「用户」页签列出成员关系落在该组织编码上的人。
    /// </summary>
    public class SysOrgPageView : PageView<SysOrg>
    {
        protected override void OnGlobal()
        {
            View.DomainName("组织管理");
            View.SetEditMode(EditMode.Dialog);
            View.ShowAuditProperties();
            View.SetDialogWidth("640px");

            View.AttachChild<SysUserOrg>("Users", SysOrgUserPageView.OrgRowParameter).Header("用户").UseView<SysOrgUserPageView>();

            View.Layout(root => root
                .Row("*", x => x.Master())
                .Row("Auto")
                .Row("*", tabs => tabs.AsTabs()
                    .Child("Users")));

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddSaveCommand();
                toolbar.AddDeleteCommand();
                toolbar.AddExportCommand();
            });
        }

        protected override void OnQuery()
        {
            View.ColumnDefinitions("260px", "260px", "260px");
            View.BindProperty(p => p.OrgCode).Header("组织编码").GridRow(1).GridColumn(1).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.OrgName).Header("组织名称").GridRow(1).GridColumn(2).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.OrgType).Header("组织类型").GridRow(1).GridColumn(3)
                .BindDataSource("TaxonomyTerm.ByCode").AsLookup().Parameter("taxonomyCode","OrgHierarchy");
        }

        protected override void OnList()
        {
            // 主表树形表格：扁平 ParentId → vxe transform；展开三角在序号列。与左侧 UseFilterTree 数据源独立
            View.UseTreeGrid(x => x.ParentId);
            View.OrderBy(p => p.SortOrder).OrderBy(p => p.OrgCode);
            View.BindProperty(p => p.OrgCode).Header("组织编码").ReadonlyOnUpdate();
            View.BindProperty(p => p.OrgName).Header("组织名称");
            View.BindProperty(p => p.OrgTypeName).Header("组织类型").Readonly();
            View.BindProperty(p => p.SortOrder).Header("排序号");
            View.BindProperty(p => p.IsLoginOrg).Header("可作为登录组织").AsCheckbox();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
        }

        protected override void OnDetails()
        {
            View.ColumnDefinitions("1fr", "1fr");
            View.BindProperty(p => p.OrgCode).Header("组织编码").Required().ReadonlyOnUpdate()
                .GridRow(1).GridColumn(1);
            View.BindProperty(p => p.OrgName).Header("组织名称").Required()
                .GridRow(1).GridColumn(2);
            View.BindProperty(p => p.ParentId).Header("上级组织")
                .GridRow(2).GridColumn(1)
                .BindDataSource("Organization.ById").AsLookup();
            View.BindProperty(p => p.OrgType).Header("组织类型")
                .GridRow(2).GridColumn(2)
                .BindDataSource("TaxonomyTerm.ByCode").AsLookup().Parameter("taxonomyCode","OrgHierarchy");
            View.BindProperty(p => p.SortOrder).Header("排序号").AsNumber().DefaultValue(0)
                .GridRow(3).GridColumn(1);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true)
                .GridRow(3).GridColumn(2);
            View.BindProperty(p => p.IsLoginOrg).Header("可作为登录组织").AsCheckbox().DefaultValue(false).GridRow(4).GridColumn(1);
            View.BindProperty(p => p.Description).Header("描述").AsMemo()
                .GridRow(5).GridColumn(1).GridColSpan(2);
        }



        protected override async Task OnFetchedAsync(IReadOnlyList<SysOrg> items, IServiceProvider sp)
        {
            if (items.Count == 0) return;
            var db = sp.GetRequiredService<ISqlSugarClient>();
            // One batch for this page; retain labels for disabled terms and support both stored IDs and codes.
            var terms = await db.Queryable<TaxonomyTerm>()
                .Where(t => !t.IsDeleted)
                .Where(t => SqlFunc.Subqueryable<Taxonomy>()
                    .Where(tax => tax.Id == t.TaxonomyId && tax.Code == "OrgHierarchy" && !tax.IsDeleted).Any())
                .ToListAsync();
            var byId = terms.ToDictionary(t => t.Id.ToString(), t => t.Name);
            var byCode = terms.GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.First().Name);
            foreach (var item in items)
            {
                // The declared field is Code; an ID is accepted for existing cascader values.
                item.LoadOrgTypeName(byCode.GetValueOrDefault(item.OrgType)
                    ?? byId.GetValueOrDefault(item.OrgType));
            }
        }

        protected override IQueryable<SysOrg> OnQuerying(IQueryable<SysOrg> query, string? filter, IServiceProvider sp)
        {
            if (!SysOrgTreeRules.TryReadTreeNodeId(filter, out var id))
                return query;
            var db = sp.GetService<ISqlSugarClient>();
            if (db == null)
                return query;
            var selected = db.Queryable<SysOrg>().First(o => o.Id == id);
            if (selected == null)
                return query.Where(o => o.Id == id);
            var path = SysOrgTreeRules.PathOf(selected);
            return query.Where(o => o.Id == id || o.IdPath.StartsWith(path));
        }

    }
}
