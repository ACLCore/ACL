using ACL.SharedEntities;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.ModuleManager.Pages
{
    /// <summary>
    /// 模块定义页「接口」页签。数据由扫描写入（SYS_MODULE_API），这里只读展示，不提供新增/删除。
    /// </summary>
    public class SysModuleApiPageView : PageViewConfig<SysModuleApi>
    {
        protected override void OnGlobal()
        {
            View.ViewCode("SysModuleApi");
            View.DomainName("接口");
            View.ShowQueryInChildTab();
            View.ConfigureToolbar(toolbar => { });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.FullPath).Header("路径").SearchLike().EnableSearchOnEnter();
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.HttpMethod).Header("方法").Readonly();
            View.BindProperty(p => p.FullPath).Header("路径").Readonly();
            View.BindProperty(p => p.Description).Header("说明").Readonly();
            View.BindProperty(p => p.AuthMode).Header("鉴权方式").Readonly();
            View.BindProperty(p => p.PermissionCode).Header("权限码").Readonly();
            View.BindProperty(p => p.ServiceName).Header("服务").Readonly();
            View.BindProperty(p => p.MethodName).Header("方法名").Readonly();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.HttpMethod).Header("方法").Readonly();
            View.BindProperty(p => p.FullPath).Header("路径").Readonly();
            View.BindProperty(p => p.PermissionCode).Header("权限码").Readonly();
            View.BindProperty(p => p.Description).Header("说明").Readonly();
        }
    }
}
