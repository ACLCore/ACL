using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Foundation.Taxonomy.Pages
{
    /// <summary>层级分类。层级树在子表页签中维护，支持拖拽改父级。</summary>
    public class TaxonomyPageView : PageView<ACL.SharedEntities.Taxonomy>
    {
        protected override void OnGlobal()
        {
            View.DomainName("层级分类");
            // 词汇表仍是扁平列表；层级树在下方子表（TreeGrid 行内 + 拖拽）
            View.SetEditMode(EditMode.Dialog);
            View.ShowAuditProperties();
            View.SetDialogWidth("640px");
            View.BindChildProperty(p => p.Terms).Header("层级明细")
                .UseView<TaxonomyTermPageView>();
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
            View.BindProperty(p => p.Code).Header("编码").GridRow(1).GridColumn(1).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Name).Header("名称").GridRow(1).GridColumn(2).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").GridRow(1).GridColumn(3).AsCheckbox();
        }

        protected override void OnList()
        {
            View.OrderBy(p => p.SortOrder).OrderBy(p => p.Code);
            View.BindProperty(p => p.Code).Header("编码");
            View.BindProperty(p => p.Name).Header("名称");
            View.BindProperty(p => p.SortOrder).Header("排序号");
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
            View.BindProperty(p => p.Description).Header("说明");
        }

        protected override void OnDetails()
        {
            View.ColumnDefinitions("1fr", "1fr");
            View.BindProperty(p => p.Code).Header("编码").Required().ReadonlyOnUpdate()
                .GridRow(1).GridColumn(1);
            View.BindProperty(p => p.Name).Header("名称").Required()
                .GridRow(1).GridColumn(2);
            View.BindProperty(p => p.SortOrder).Header("排序号").AsNumber().DefaultValue(0)
                .GridRow(2).GridColumn(1);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true)
                .GridRow(2).GridColumn(2);
            View.BindProperty(p => p.Description).Header("说明").AsMemo()
                .GridRow(3).GridColumn(1).GridColSpan(2);
        }


    }
}
