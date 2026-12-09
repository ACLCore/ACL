using System;
using System.Linq;
using ACLPlugins.Core.PageConfig;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.UI.Definition.ClientMetaModel
{
    /// <summary>
    /// PageView 页面业务配置扩展方法：支持 View.UsePageConfig(...)
    /// 自动在单据工具栏注入配置齿轮按钮，支持按需加载当前 PageCode 的开关项与编码规则下拉选择器
    /// </summary>
    public static class PageConfigViewExtensions
    {
        /// <summary>
        /// 声明当前视图启用页面业务配置。
        /// 未指定 pageCode 时回退到实体名。
        /// </summary>
        public static ViewBuilder<TEntity> UsePageConfig<TEntity>(
            this ViewBuilder<TEntity> view,
            Action<PageConfigOptions<TEntity>>? configure = null)
        {
            var options = new PageConfigOptions<TEntity>
            {
                PageCode = view.Meta.EntityName
            };
            configure?.Invoke(options);
            if (string.IsNullOrWhiteSpace(options.PageCode))
                options.PageCode = view.Meta.EntityName;

            view.Meta.PageCode = options.PageCode;
            view.Meta.HasNumberRule = options.Definitions.Any(d =>
                string.Equals(d.ConfigType, PageConfigConstants.TypeNumberRule,
                    StringComparison.OrdinalIgnoreCase));

            // 注册配置项 + EntityType → PageCode 逆向映射
            PageConfigRegistry.Register(typeof(TEntity), options);

            // 注入配置齿轮按钮
            InjectDrawerButton(view);
            return view;
        }

        /// <summary>
        /// 声明当前视图启用页面业务配置（显式 PageCode + 强类型 Lambda）。
        /// 安全委托到无参重载（无参重载已构造 PageConfigOptions&lt;TEntity&gt;，不强转）。
        /// </summary>
        public static ViewBuilder<TEntity> UsePageConfig<TEntity>(
            this ViewBuilder<TEntity> view,
            string pageCode,
            Action<PageConfigOptions<TEntity>>? configure = null)
        {
            return view.UsePageConfig(opt =>
            {
                opt.PageCode = pageCode;
                configure?.Invoke(opt);
            });
        }

        /// <summary>
        /// PageViewConfig 级别扩展方法
        /// </summary>
        public static PageViewConfig<TEntity> UsePageConfig<TEntity>(
            this PageViewConfig<TEntity> pageView,
            Action<PageConfigOptions<TEntity>>? configure = null)
        {
            pageView.View.UsePageConfig(configure);
            return pageView;
        }

        /// <summary>
        /// PageViewConfig 级别扩展方法（显式 PageCode）
        /// </summary>
        public static PageViewConfig<TEntity> UsePageConfig<TEntity>(
            this PageViewConfig<TEntity> pageView,
            string pageCode,
            Action<PageConfigOptions<TEntity>>? configure = null)
        {
            pageView.View.UsePageConfig(pageCode, configure);
            return pageView;
        }

        private static void InjectDrawerButton<TEntity>(ViewBuilder<TEntity> view)
        {
            view.ConfigureToolbar(toolbar =>
            {
                if (!view.Meta.Commands.Any(c => c.Code == PageConfigConstants.DrawerCommandCode))
                {
                    var cmd = toolbar.AddCommand(
                        PageConfigConstants.DrawerCommandCode,
                        PageConfigConstants.DrawerCommandLabel);
                    cmd.HasIcon(PageConfigConstants.DrawerCommandIcon);
                    cmd.WithAppearance("stealth");
                    cmd.WithCommandJs(PageConfigConstants.DrawerCommandScriptUrl);

                    var cmdMeta = view.Meta.Commands
                        .FirstOrDefault(c => c.Code == PageConfigConstants.DrawerCommandCode);
                    if (cmdMeta != null)
                    {
                        cmdMeta.RequiresBlazorCircuit = false;
                        cmdMeta.AllowAnonymous = false;
                    }
                }
            });
        }
    }
}
