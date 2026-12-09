using ACL.SharedEntities;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.ModuleManager.Pages
{
    /// <summary>
    /// 功能模块管理页面配置。
    /// 工具栏挂载"扫描识别模块"命令：重新扫描所有插件模块，
    /// 同步 模块 → 页面视图 / 操作按钮 / 接口 / AI 工具 权限目录。
    /// </summary>
    public class SysModulePageView : PageViewConfig<SysModule>
    {
        protected override void OnGlobal()
        {
            View.DomainName("模块定义");
            View.SetEditMode(EditMode.Dialog);

            View.ConfigureToolbar(toolbar =>
            {
                // 纯前端命令：JS 直接调用 POST /api/module-manager/scan，无需后端 Handler
                toolbar.AddCommand("ScanModules", "扫描识别模块")
                       .HasIcon("bi bi-arrow-repeat")
                       .WithAppearance("accent")
                       .WithCommandJs("/_content/ACLPlugins.ModuleManager/commands/ScanModulesCommand.js");

                toolbar.AddCreateCommand();
                toolbar.AddSaveCommand();
                toolbar.AddDeleteCommand();
            });

            // 子表：页面视图 / 接口 / AI 工具三个页签；右侧按钮列跟随选中的页面视图。
            View.AttachChild(p => p.PageViews).Header("页面与选择器");
            View.AttachChild(p => p.Apis).Header("接口").UseView<SysModuleApiPageView>();
            View.AttachChild(p => p.AiTools).Header("AI 工具").UseView<SysModuleAiToolPageView>();

            View.Layout(root => root
                .Row("*", x => x.Master())
                .Row("Auto")
                .Row("*", bottom => bottom
                    .Column("2*", left => left.AsTabs()
                        .Child(p => p.PageViews)
                        .Child(p => p.Apis)
                        .Child(p => p.AiTools))
                    .Column("Auto")
                    .Column("*", right => right.ChildrenOf(p => p.PageViews, pv => pv.Buttons))));
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.ModuleCode).Header("模块编码");
            View.BindProperty(p => p.DisplayName).Header("显示名称");
            View.BindProperty(p => p.Tags).Header("标签").SearchLike();
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.ModuleCode).Header("模块编码").Required();
            View.BindProperty(p => p.DisplayName).Header("显示名称").Required();
            View.BindProperty(p => p.Tags).Header("模块标签");
            View.BindProperty(p => p.Platform).Header("平台");
            View.BindProperty(p => p.IsBuiltIn).Header("是否内置").AsCheckbox();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
            View.BindProperty(p => p.SortOrder).Header("排序号");
            View.BindProperty(p => p.Description).Header("模块说明");
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.ModuleCode).Header("模块编码").Required();
            View.BindProperty(p => p.DisplayName).Header("显示名称").Required();
            View.BindProperty(p => p.Tags).Header("模块标签");
            View.BindProperty(p => p.Description).Header("模块说明");
        }
    }
}
