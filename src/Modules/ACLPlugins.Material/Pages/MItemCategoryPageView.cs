using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.Material.Services;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Material.Pages
{
    public class MItemCategoryPageView : PageView<MItemCategory>
    {
        protected override void OnGlobal()
        {
            View.DomainName("物料分类");
            View.SetEditMode(EditMode.Dialog);
            View.ShowAuditProperties();
            View.SetDialogWidth("640px");
            View.UseFilterTree<MItemCategory>(c =>
            {
                c.Title = "分类树";
                c.EnabledOnly = false;
            });

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddSaveCommand();
                toolbar.AddDeleteCommand();
                toolbar.AddExportCommand();
                toolbar.AddImportCommand();
            });
        }

        protected override void OnQuery()
        {
            View.ColumnDefinitions("260px", "260px", "260px");
            View.BindProperty(p => p.Code).Header("分类编码").GridRow(1).GridColumn(1).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Name).Header("分类名称").GridRow(1).GridColumn(2).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.ItemType).Header("适用形态").GridRow(1).GridColumn(3).AsDropdown();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").GridRow(2).GridColumn(1).AsCheckbox().EnableSearchOnEnter();
        }

        protected override void OnList()
        {
            // 主表树形表格：扁平 ParentId → vxe transform；展开三角在序号列。与左侧 UseFilterTree 数据源独立
            View.UseTreeGrid(x => x.ParentId);
            View.OrderBy(p => p.SortOrder).OrderBy(p => p.Code);
            View.BindProperty(p => p.Code).Header("分类编码");
            View.BindProperty(p => p.Name).Header("分类名称");
            View.BindProperty(p => p.ItemType).Header("适用形态").AsDropdown();
            View.BindProperty(p => p.Level).Header("层级");
            View.BindProperty(p => p.IsLeaf).Header("末级").AsCheckbox();
            View.BindProperty(p => p.SortOrder).Header("排序号");
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
        }

        protected override void OnDetails()
        {
            View.ColumnDefinitions("1fr", "1fr");
            View.BindProperty(p => p.Code).Header("分类编码").Required()
                .GridRow(1).GridColumn(1);
            View.BindProperty(p => p.Name).Header("分类名称").Required()
                .GridRow(1).GridColumn(2);
            View.BindProperty(p => p.ParentId).Header("父级分类")
                .GridRow(2).GridColumn(1)
                .BindDataSource<MItemCategoryDataSource>().AsLookup()

                .Parameter("currentId", p => p.Id, required: false);
            View.BindProperty(p => p.ItemType).Header("适用形态").AsDropdown()
                .GridRow(2).GridColumn(2);
            View.BindProperty(p => p.SortOrder).Header("排序号").AsNumber().DefaultValue(0)
                .GridRow(3).GridColumn(1);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true)
                .GridRow(3).GridColumn(2);
            View.BindProperty(p => p.Description).Header("描述").AsMemo()
                .GridRow(4).GridColumn(1).GridColSpan(2);
        }



        protected override IQueryable<MItemCategory> OnQuerying(IQueryable<MItemCategory> query, string? filter, IServiceProvider sp)
        {
            if (!CategoryTreeRules.TryReadTreeCategoryId(filter, out var id))
                return query;

            var db = sp.GetService<ISqlSugarClient>();
            if (db == null)
                return query;

            var selected = db.Queryable<MItemCategory>().First(c => c.Id == id);
            if (selected == null)
                return query.Where(c => c.Id == id);

            var path = string.IsNullOrWhiteSpace(selected.IdPath) || selected.IdPath == "/"
                ? $"/{selected.Id}/"
                : selected.IdPath;
            var ids = db.Queryable<MItemCategory>()
                .Where(c => c.IdPath.StartsWith(path))
                .Select(c => c.Id)
                .ToList();
            if (ids.Count == 0)
                ids.Add(id);
            return query.Where(c => ids.Contains(c.Id));
        }
    }
}
