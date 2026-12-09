using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Material.Pages
{
    public class MItemPropertyDefinitionPageView : PageView<MItemPropertyDefinition>
    {
        protected override void OnGlobal()
        {
            View.DomainName("物料属性定义");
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
            View.ColumnDefinitions("260px", "260px", "260px");
            View.BindProperty(p => p.Code).Header("属性编码").GridRow(1).GridColumn(1).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Name).Header("属性名称").GridRow(1).GridColumn(2).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.PropertyType).Header("值类型").GridRow(1).GridColumn(3).AsDropdown();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").GridRow(2).GridColumn(1).AsCheckbox().EnableSearchOnEnter();
        }

        protected override void OnList()
        {
            View.OrderBy(p => p.SortOrder).OrderBy(p => p.Code);
            View.BindProperty(p => p.Code).Header("属性编码");
            View.BindProperty(p => p.Name).Header("属性名称");
            View.BindProperty(p => p.PropertyType).Header("值类型").AsDropdown();
            View.BindProperty(p => p.ItemType).Header("适用分类").AsDropdown();
            View.BindProperty(p => p.SortOrder).Header("排序号");
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
        }

        protected override void OnDetails()
        {
            View.ColumnDefinitions("1fr", "1fr");
            View.BindProperty(p => p.Code).Header("属性编码").Required()
                .GridRow(1).GridColumn(1);
            View.BindProperty(p => p.Name).Header("属性名称").Required()
                .GridRow(1).GridColumn(2);
            View.BindProperty(p => p.PropertyType).Header("值类型").AsDropdown().Required()
                .DefaultValue(MItemPropertyType.Text)
                .GridRow(2).GridColumn(1);
            View.BindProperty(p => p.ItemType).Header("适用分类").AsDropdown()
                .GridRow(2).GridColumn(2);
            View.BindProperty(p => p.SortOrder).Header("排序号").AsNumber().DefaultValue(0)
                .GridRow(3).GridColumn(1);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true)
                .GridRow(3).GridColumn(2);
        }


    }
}
