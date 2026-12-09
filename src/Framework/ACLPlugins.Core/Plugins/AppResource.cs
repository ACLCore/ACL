using System;
using System.Collections.Generic;
using ACLPlugins.Security;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 页面定义与入口类型；不代表页面最终使用的渲染技术。
    /// </summary>
    public enum PageType
    {
        /// <summary>由 PageViewConfig / 页面元数据驱动的通用页面。</summary>
        MetaPage,
        /// <summary>手写 Blazor 路由入口，内部可以嵌入其他前端组件。</summary>
        BlazorPage,
        /// <summary>通过扩展宿主加载的 Vue 组件。</summary>
        VuePage,
        /// <summary>通过扩展宿主加载的 React 组件。</summary>
        ReactPage,
        IFrame,
        Link
    }

    public class AppResource
    {
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string Category { get; set; } = "";

        /// <summary>
        /// 页面定义方式或入口类型。默认由元数据驱动；自定义入口必须显式声明。
        /// </summary>
        public PageType PageType { get; set; } = PageType.MetaPage;
        public string? Path { get; set; }
        public string? MenuIcon { get; set; }

        /// <summary>
        /// 关联的领域实体类型（可选，用于数据权限自动挂载与元数据解析）
        /// </summary>
        public Type? EntityType { get; set; }

        /// <summary>
        /// 实体作用域全称（由 EntityType 自动提取，例如：Namespace.EntityName）
        /// </summary>
        public string? ScopeKey => EntityType?.FullName;

        /// <summary>
        /// 所属模块名称（由 EntityType 程序集自动提取）
        /// </summary>
        public string? ModuleCode => EntityType?.Assembly.GetName().Name;

        // Security Options
        public bool IsAdminOnly { get; set; } = false;

        /// <summary>
        /// 自定义页面（Vue/React/IFrame 等非实体页面）声明的可控操作。
        /// 实体页面的按钮由 ConfigureToolbar 自动发现，不需要在这里声明。
        /// </summary>
        public List<PageAction> CustomActions { get; set; } = new();
    }

    public interface IAppResourceProvider
    {
        IEnumerable<AppResource> GetResources();
    }
}
