using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Foundation.Unit.Pages
{
    /// <summary>
    /// 计量单位主数据页面（供物料、化验等模块 Lookup 引用）。
    /// </summary>
    public class MeasureUnitPageView : PageView<MeasureUnit>
    {
        protected override void OnGlobal()
        {
            View.DomainName("计量单位");
            View.SetEditMode(EditMode.Dialog);
            View.ShowAuditProperties();
            View.SetDialogWidth("640px");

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
            // 定义 3 列网格（每列 260px）
            View.ColumnDefinitions("260px", "260px", "260px");

            // 第 1 行：单位编码 (第1列) | 单位名称 (第2列) | 类别 (第3列)
            View.BindProperty(p => p.Code).Header("单位编码").GridRow(1).GridColumn(1).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Name).Header("单位名称").GridRow(1).GridColumn(2).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Category).Header("类别").GridRow(1).GridColumn(3).AsDropdown().EnableSearchOnEnter();

            // 第 2 行：创建时间范围（跨 2 列） | 是否启用 (第3列)
            View.BindProperty(p => p.CreatedAt).Header("创建时间").GridRow(2).GridColumn(1).ColSpan(2).AsDateRange();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").GridRow(2).GridColumn(3).AsCheckbox().EnableSearchOnEnter();
        }

        protected override void OnList()
        {
            View.OrderBy(p => p.SortOrder).OrderBy(p => p.Code);
            View.ShowCheckbox();
            View.HideSeq();
            View.BindProperty(p => p.Code).Header("单位编码").ReadonlyOnUpdate();
            View.BindProperty(p => p.Name).Header("单位名称");
            View.BindProperty(p => p.Symbol).Header("符号");
            View.BindProperty(p => p.Category).Header("类别").AsDropdown();
            View.BindProperty(p => p.Precision).Header("小数位数");
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
            View.BindProperty(p => p.SortOrder).Header("排序号");
        }

        protected override void OnDetails()
        {
            View.ColumnDefinitions("1fr", "1fr");

            View.BindProperty(p => p.Code).Header("单位编码").Required().ReadonlyOnUpdate()
                .GridRow(1).GridColumn(1);
            View.BindProperty(p => p.Name).Header("单位名称").Required()
                .GridRow(1).GridColumn(2);
            View.BindProperty(p => p.Symbol).Header("符号")
                .GridRow(2).GridColumn(1);
            View.BindProperty(p => p.Category).Header("类别").AsDropdown()
                .GridRow(2).GridColumn(2);
            View.BindProperty(p => p.Precision).Header("小数位数").AsNumber().DefaultValue(0)
                .GridRow(3).GridColumn(1);
            View.BindProperty(p => p.SortOrder).Header("排序号").AsNumber().DefaultValue(0)
                .GridRow(3).GridColumn(2);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true)
                .GridRow(4).GridColumn(1);
            View.BindProperty(p => p.Remark).Header("备注").AsMemo()
                .GridRow(5).GridColumn(1).GridColSpan(2);
        }

        /// <summary>其他模块 Lookup 弹窗列。</summary>



    }
}
