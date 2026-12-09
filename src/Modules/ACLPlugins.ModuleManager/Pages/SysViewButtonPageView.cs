using ACL.SharedEntities;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.ModuleManager.Pages
{
    /// <summary>
    /// 操作按钮管理页面配置。
    /// </summary>
    public class SysViewButtonPageView : PageViewConfig<SysViewCommand>
    {
        protected override void OnGlobal()
        {
            View.DomainName("操作按钮管理");
            View.SetEditMode(EditMode.Dialog);

            // 由扫描维护，只读：不提供新增、保存、删除（服务端 DataOperations 也会拒绝）。
            View.ConfigureToolbar(toolbar => { });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.ButtonCode).Header("权限编码");
            View.BindProperty(p => p.DisplayName).Header("显示名称");
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.PageViewId).Header("所属页面视图").Required();
            View.BindProperty(p => p.ButtonCode).Header("权限编码").Required();
            View.BindProperty(p => p.DisplayName).Header("显示名称").Required();
            View.BindProperty(p => p.Icon).Header("图标");
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
            View.BindProperty(p => p.SortOrder).Header("排序号");
            View.BindProperty(p => p.Description).Header("按钮说明");
        }
    }
}
