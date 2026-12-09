using ACL.SharedEntities;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.ModuleManager.Pages
{
    /// <summary>
    /// 页面视图管理页面配置。
    /// </summary>
    public class SysPageViewPageView : PageViewConfig<SysPageView>
    {
        protected override void OnGlobal()
        {
            View.DomainName("页面视图管理");
            View.SetEditMode(EditMode.Dialog);

            // 由扫描维护，只读：不提供新增、保存、删除（服务端 DataOperations 也会拒绝）。
            View.ConfigureToolbar(toolbar => { });

            // 孙表：供父页 Layout.ChildrenOf(PageViews) 递归发现
            View.AttachChild(p => p.Buttons).Header("操作按钮");
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.ViewCode).Header("视图编码");
            View.BindProperty(p => p.DisplayName).Header("显示名称");
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.ModuleId).Header("所属模块").Required();
            View.BindProperty(p => p.ViewCode).Header("视图编码").Required();
            View.BindProperty(p => p.DisplayName).Header("显示名称").Required();
            View.BindProperty(p => p.ResourceKind).Header("资源类型").Readonly();
            View.BindProperty(p => p.SortOrder).Header("排序号");
            View.BindProperty(p => p.Description).Header("视图说明");
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.ViewCode).Header("视图编码").Required();
            View.BindProperty(p => p.DisplayName).Header("显示名称").Required();
            View.BindProperty(p => p.ResourceKind).Header("资源类型").Readonly();
            View.BindProperty(p => p.SortOrder).Header("排序号");
            View.BindProperty(p => p.Description).Header("视图说明");
        }
    }
}
