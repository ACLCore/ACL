using ACL.SharedEntities;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.SupplierManager
{
    public class SupplierAddressPageView : PageViewConfig<SupplierAddress>
    {
        protected override void OnGlobal()
        {
            View.DomainName("供应商地址");
            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand("新增地址");
                toolbar.AddSaveCommand("保存");
                toolbar.AddDeleteCommand("删除");
            });
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.AddressCode).Header("地址编码");
            View.BindProperty(p => p.Country).Header("国家");
            View.BindProperty(p => p.Province).Header("省份");
            View.BindProperty(p => p.City).Header("城市");
            View.BindProperty(p => p.DetailAddress).Header("详细地址");
            View.BindProperty(p => p.ContactPerson).Header("联系人");
            View.BindProperty(p => p.Phone).Header("电话");
            View.BindProperty(p => p.IsDefault).Header("默认").AsCheckbox();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.AddressCode).Header("地址编码").Required();
            View.BindProperty(p => p.Country).Header("国家");
            View.BindProperty(p => p.Province).Header("省份");
            View.BindProperty(p => p.City).Header("城市");
            View.BindProperty(p => p.DetailAddress).Header("详细地址");
            View.BindProperty(p => p.ContactPerson).Header("联系人");
            View.BindProperty(p => p.Phone).Header("电话");
            View.BindProperty(p => p.IsDefault).Header("默认").AsCheckbox();
        }
    }
}
