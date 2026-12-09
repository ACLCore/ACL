using ACL.SharedEntities;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.ModuleManager.Pages
{
    /// <summary>
    /// 模块定义页「AI 工具」页签。数据由扫描写入（SYS_MODULE_AI_TOOL），这里只读展示。
    /// </summary>
    public class SysModuleAiToolPageView : PageViewConfig<SysModuleAiTool>
    {
        protected override void OnGlobal()
        {
            View.ViewCode("SysModuleAiTool");
            View.DomainName("AI 工具");
            View.ShowQueryInChildTab();
            View.ConfigureToolbar(toolbar => { });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.ToolName).Header("工具名").SearchLike().EnableSearchOnEnter();
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.ToolName).Header("工具名").Readonly();
            View.BindProperty(p => p.PromptTitle).Header("标题").Readonly();
            View.BindProperty(p => p.ToolDescription).Header("说明").Readonly();
            View.BindProperty(p => p.PermissionCode).Header("权限码").Readonly();
            View.BindProperty(p => p.HttpMethod).Header("方法").Readonly();
            View.BindProperty(p => p.FullPath).Header("路径").Readonly();
            View.BindProperty(p => p.ConfirmBeforeExecute).Header("执行前确认").AsCheckbox().Readonly();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.ToolName).Header("工具名").Readonly();
            View.BindProperty(p => p.PermissionCode).Header("权限码").Readonly();
            View.BindProperty(p => p.ToolDescription).Header("说明").Readonly();
        }
    }
}
