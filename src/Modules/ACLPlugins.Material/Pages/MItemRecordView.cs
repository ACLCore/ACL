using ACLPlugins.Shared.Contracts;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Material.Services;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.ClientMetaModel.Extensions;

namespace ACLPlugins.Material.Pages
{
    public class MItemRecordView : ContentView<MItem>
    {
        protected override void OnGlobal()
        {
            View.ViewCode("MItemRecord");
            View.Silent();
            View.DomainName("基本资料");
            View.ShowAuditProperties();
            View.ConfigureToolbar(t => t.AddSaveCommand());
        }

        protected override void OnContent()
        {
            View.ColumnDefinitions("1fr", "1fr", "1fr");

            View.BindProperty(p => p.Code).Header("物料编码").Required()
                .Readonly(p => p.PersistenceStatus != PersistenceStatus.New)
                .Group("基本资料")
                .GridRow(1).GridColumn(1);
            View.BindProperty(p => p.Name).Header("物料名称").Required()
                .Group("基本资料")
                .GridRow(1).GridColumn(2);
            View.BindProperty(p => p.ShortDescription).Header("物料简称")
                .Group("基本资料")
                .GridRow(1).GridColumn(3);

            View.BindProperty(p => p.Type).Header("形态").AsDropdown().Required()
                .DefaultValue(MItemType.Product)
                .Info("成品 / 半成品 / 原材料。主分类只显示匹配该形态的叶子。")
                .Group("基本资料")
                .GridRow(2).GridColumn(1);
            View.BindProperty(p => p.ItemSourceType).Header("来源类型").AsDropdown().Required()
                .Group("基本资料")
                .GridRow(2).GridColumn(2);
            View.BindProperty(p => p.CategoryId).Header("物料分类").Required()
                .DependsOn(p => p.Type)
                .Group("基本资料")
                .GridRow(2).GridColumn(3)
                .BindDataSource<MItemCategoryDataSource>().AsLookup()
                .MustBeLeaf()
                .Parameter("itemType", p => p.Type);

            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsSwitch().DefaultValue(true)
                .Group("基本资料")
                .GridRow(3).GridColumn(1);
            View.BindProperty(p => p.IsVirtualPart).Header("虚拟件").AsCheckbox()
                .Group("基本资料")
                .GridRow(3).GridColumn(2);
            View.BindProperty(p => p.IsKeyMaterial).Header("关键件").AsCheckbox()
                .Group("基本资料")
                .GridRow(3).GridColumn(3);

            View.BindProperty(p => p.Specification).Header("规格")
                .Group("规格图号")
                .GridRow(4).GridColumn(1);
            View.BindProperty(p => p.Model).Header("型号")
                .Group("规格图号")
                .GridRow(4).GridColumn(2);
            View.BindProperty(p => p.Color).Header("颜色")
                .Group("规格图号")
                .GridRow(4).GridColumn(3);

            View.BindProperty(p => p.DrawingNo).Header("图号")
                .Group("规格图号")
                .GridRow(5).GridColumn(1);
            View.BindProperty(p => p.Version).Header("图号版本")
                .Group("规格图号")
                .GridRow(5).GridColumn(2);
            View.BindProperty(p => p.EnglishDescription).Header("英文描述")
                .Group("规格图号")
                .GridRow(5).GridColumn(3);

            View.BindProperty(p => p.ErpCode).Header("ERP编码")
                .Group("对照编码")
                .GridRow(6).GridColumn(1);
            View.BindProperty(p => p.GoodsBarcode).Header("商品条码")
                .Group("对照编码")
                .GridRow(6).GridColumn(2);

            View.BindProperty(p => p.UnitCode).Header("基本单位").Required()
                .Group("计量")
                .GridRow(7).GridColumn(1)
                .BindDataSource("MeasureUnit").AsDropdown()
                .Fill<MeasureUnitOption>(fill => fill.Set(p => p.Precision, unit => unit.Precision));
            View.BindProperty(p => p.Precision).Header("单位精度").AsNumber().DefaultValue(0)
                .Group("计量")
                .GridRow(7).GridColumn(2);
            View.BindProperty(p => p.PurchaseUnit).Header("采购单位")
                .Info("空则与基本单位相同。")
                .Group("计量")
                .GridRow(7).GridColumn(3)
                .BindDataSource("MeasureUnit").AsDropdown();

            View.BindProperty(p => p.PurchaseUnitRatio).Header("采购换算比").AsNumber().DefaultValue(1m)
                .Info("1 采购单位 = N 基本单位。采购单位为空时固定为 1。")
                .Group("计量")
                .GridRow(8).GridColumn(1);
            View.BindProperty(p => p.MinPackingQty).Header("最小包装数").AsNumber()
                .Group("计量")
                .GridRow(8).GridColumn(2);
            View.BindProperty(p => p.PurchaseLeadTime).Header("采购提前期(天)").AsNumber()
                .Group("计量")
                .GridRow(8).GridColumn(3);

            View.BindProperty(p => p.Length).Header("长(CM)").AsNumber()
                .Group("外形")
                .GridRow(9).GridColumn(1);
            View.BindProperty(p => p.Width).Header("宽(CM)").AsNumber()
                .Group("外形")
                .GridRow(9).GridColumn(2);
            View.BindProperty(p => p.Height).Header("高(CM)").AsNumber()
                .Group("外形")
                .GridRow(9).GridColumn(3);
            View.BindProperty(p => p.Volume).Header("体积").AsNumber()
                .Group("外形")
                .GridRow(10).GridColumn(1);
            View.BindProperty(p => p.Weight).Header("重量").AsNumber()
                .Group("外形")
                .GridRow(10).GridColumn(2);

            View.BindProperty(p => p.NeedIncomingInspect).Header("来料检验").AsCheckbox()
                .Info("仅外购、外协可勾选。自制件不走来料检。")
                .Group("质量与追溯")
                .GridRow(11).GridColumn(1);
            View.BindProperty(p => p.LotControl).Header("批次管理").AsCheckbox()
                .Group("质量与追溯")
                .GridRow(11).GridColumn(2);
            View.BindProperty(p => p.NeedTracing).Header("需要追溯").AsCheckbox()
                .Group("质量与追溯")
                .GridRow(11).GridColumn(3);
            View.BindProperty(p => p.ShelfLifeDays).Header("保质期(天)").AsNumber()
                .Group("质量与追溯")
                .GridRow(12).GridColumn(1);

            View.BindProperty(p => p.Remark).Header("备注").AsMemo()
                .Group("质量与追溯")
                .GridRow(13).GridColumn(1).GridColSpan(3);
            View.BindProperty(p => p.Description).Header("描述").AsMemo()
                .Group("质量与追溯")
                .GridRow(14).GridColumn(1).GridColSpan(3);
        }

    }
}
