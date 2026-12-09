using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.ClientMetaModel.Extensions;
using ACLPlugins.Material.Services;

namespace ACLPlugins.Material.Pages
{
    public class MItemPropertyValuePageView : PageView<MItemPropertyValue>
    {
        protected override void OnGlobal()
        {
            View.DomainName("扩展属性");
            View.SetEditMode(EditMode.Dialog);
            View.ConfigureToolbar(t =>
            {
                t.AddCreateCommand();
                t.AddSaveCommand();
                t.AddDeleteCommand();
            });
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.DefinitionId).Header("属性")
                .BindDataSource<MItemPropertyDefinitionDataSource>().AsLookup();
            View.BindProperty(p => p.Value).Header("属性值");
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.DefinitionId).Header("属性").Required()
                .BindDataSource<MItemPropertyDefinitionDataSource>().AsLookup();
            View.BindProperty(p => p.Value).Header("属性值").Required();
        }
    }
}
