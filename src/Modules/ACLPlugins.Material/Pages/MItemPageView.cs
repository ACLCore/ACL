using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.Material.Services;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Material.Pages
{
    public class MItemPageView : PageView<MItem>
    {
        protected override void OnGlobal()
        {
            View.DomainName("物料");
            View.EditWith<MItemRecordView>(EditMode.Dialog);
            View.ShowAuditProperties();
            View.UseFilterTree<MItemCategory>(c =>
            {
                c.Title = "物料分类";
                c.EnabledOnly = true;
            });
            View.BindChildProperty(p => p.PropertyValueList).Header("扩展属性");
            View.UseAttachments();
            View.Layout(root => root
                .Row("*", x => x.Master())
                .Row("Auto")
                .Row("*", tabs => tabs.AsTabs()
                    .Part<MItemRecordView>(p => p.Id)
                    .Child(p => p.PropertyValueList)
                    .ContributedParts()));

            View.ConfigureToolbar(toolbar =>
            {
                var create = toolbar.AddCreateCommand();
                var edit = toolbar.AddEditCommand();
                toolbar.ForCommands(create, edit);
                toolbar.AddDetailCommand("查看");
                toolbar.AddDeleteCommand();
                toolbar.AddExportCommand();
                toolbar.AddImportCommand();
            });
        }

        protected override void OnQuery()
        {
            View.ColumnDefinitions("240px", "240px", "240px");
            View.BindProperty(p => p.Code).Header("物料编码").GridRow(1).GridColumn(1).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Name).Header("物料名称").GridRow(1).GridColumn(2).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Specification).Header("规格型号").GridRow(1).GridColumn(3).SearchLike();
            View.BindProperty(p => p.Type).Header("形态").GridRow(2).GridColumn(1).AsDropdown();
            View.BindProperty(p => p.ItemSourceType).Header("来源类型").GridRow(2).GridColumn(2).AsDropdown();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").GridRow(2).GridColumn(3).AsCheckbox();
        }

        protected override void OnList()
        {
            View.OrderBy(p => p.Code);
            View.BindProperty(p => p.Code).Header("物料编码");
            View.BindProperty(p => p.Name).Header("物料名称");
            View.BindProperty(p => p.Specification).Header("规格");
            View.BindProperty(p => p.Model).Header("型号");
            View.BindProperty(p => p.Color).Header("颜色");
            View.BindProperty(p => p.UnitCode).Header("单位");
            View.BindProperty(p => p.Type).Header("形态").AsDropdown();
            View.BindProperty(p => p.ItemSourceType).Header("来源类型").AsDropdown();
            View.BindProperty(p => p.CategoryId).Header("分类")
                .BindDataSource<MItemCategoryDataSource>().AsLookup();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
        }



        protected override void OnImport()
        {
            View.BindProperty(p => p.Code).Header("物料编码").Required();
            View.BindProperty(p => p.Name).Header("物料名称").Required();
            View.BindProperty(p => p.Type).Header("形态").Required();
            View.BindProperty(p => p.ItemSourceType).Header("来源类型").Required();
            View.BindProperty(p => p.UnitCode).Header("基本单位").Required();
            View.BindProperty(p => p.CategoryId).Header("物料分类");
            View.BindProperty(p => p.Specification).Header("规格");
            View.BindProperty(p => p.Model).Header("型号");
            View.BindProperty(p => p.Color).Header("颜色");
            View.BindProperty(p => p.DrawingNo).Header("图号");
            View.BindProperty(p => p.ErpCode).Header("ERP编码");
        }

        protected override IQueryable<MItem> OnQuerying(IQueryable<MItem> query, string? filter, IServiceProvider sp)
        {
            if (!CategoryTreeRules.TryReadTreeCategoryId(filter, out var id))
                return query;

            var db = sp.GetService<ISqlSugarClient>();
            if (db == null)
                return query;

            var selected = db.Queryable<MItemCategory>().First(c => c.Id == id);
            if (selected == null)
                return query.Where(m => m.CategoryId == id);

            var path = string.IsNullOrWhiteSpace(selected.IdPath) || selected.IdPath == "/"
                ? $"/{selected.Id}/"
                : selected.IdPath;
            var ids = db.Queryable<MItemCategory>()
                .Where(c => c.IdPath.StartsWith(path))
                .Select(c => c.Id)
                .ToList();
            if (ids.Count == 0)
                ids.Add(id);
            return query.Where(m => m.CategoryId != null && ids.Contains(m.CategoryId.Value));
        }

    }
}
