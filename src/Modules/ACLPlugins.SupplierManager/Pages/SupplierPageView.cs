using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
namespace ACLPlugins.SupplierManager
{
    /// <summary>供应商主数据页面。</summary>
    public class SupplierPageView : PageView<Supplier>
    {
        protected override void OnGlobal()
        {
            View.DomainName("供应商");
            View.SetEditMode(EditMode.Dialog);
            View.ShowAuditProperties();
            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddEditCommand();
                toolbar.AddDeleteCommand();
                toolbar.AddExportCommand();
                toolbar.AddImportCommand();
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.Code).Header("供应商编码").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Name).Header("供应商名称").SearchLike();
            View.BindProperty(p => p.Status).Header("状态").AsDropdown();
            View.BindProperty(p => p.Type).Header("供应商类型").AsDropdown();
        }

        protected override void OnList()
        {
            View.OrderBy(p => p.Code);
            View.BindProperty(p => p.Code).Header("供应商编码");
            View.BindProperty(p => p.Name).Header("供应商名称");
            View.BindProperty(p => p.ShortName).Header("简称");
            View.BindProperty(p => p.Type).Header("供应商类型").AsDropdown();
            View.BindProperty(p => p.Status).Header("状态").AsDropdown();
            View.BindProperty(p => p.Region).Header("所在区域");
            View.BindProperty(p => p.Contacts).Header("联系人");
            View.BindProperty(p => p.ContactNumber).Header("联系电话");
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.Code).Header("供应商编码").Required();
            View.BindProperty(p => p.Name).Header("供应商名称").Required();
            View.BindProperty(p => p.ShortName).Header("简称");
            View.BindProperty(p => p.EnglishName).Header("英文名称");
            View.BindProperty(p => p.Type).Header("供应商类型").AsDropdown();
            View.BindProperty(p => p.Status).Header("状态").AsDropdown().Required();
            View.BindProperty(p => p.Region).Header("所在区域");
            View.BindProperty(p => p.TaxNumber).Header("税号");
            View.BindProperty(p => p.Contacts).Header("联系人");
            View.BindProperty(p => p.ContactNumber).Header("联系电话");
            View.BindProperty(p => p.ContactAddress).Header("联系地址");
            View.BindProperty(p => p.Email).Header("电子邮箱");
            View.BindProperty(p => p.ZipCode).Header("邮编");
            View.BindProperty(p => p.ErpCode).Header("ERP编码");
            View.BindProperty(p => p.Description).Header("描述");
            View.BindProperty(p => p.Remark).Header("备注");

            View.BindChildProperty(p => p.AddressList).Header("地址簿");
            View.BindChildProperty(p => p.MaterialList).Header("供应物料");
        }



        protected override void OnImport()
        {
            View.BindProperty(p => p.Code).Header("供应商编码").Required();
            View.BindProperty(p => p.Name).Header("供应商名称").Required();
            View.BindProperty(p => p.ShortName).Header("简称");
            View.BindProperty(p => p.Type).Header("供应商类型");
            View.BindProperty(p => p.Status).Header("状态").Required();
            View.BindProperty(p => p.Region).Header("所在区域");
            View.BindProperty(p => p.Contacts).Header("联系人");
            View.BindProperty(p => p.ContactNumber).Header("联系电话");
            View.BindProperty(p => p.ErpCode).Header("ERP编码");
        }
    }
}
