using ACLPlugins.Abstractions;
using ACLPlugins.Core.Foundation.Content.Commands;

namespace ACLPlugins.Core.Foundation.Content.Definitions;

/// <summary>模型定义页动作入口：按类型关联处理器，名称和权限读取 Handler 的 Command 特性。</summary>
public static class ContentTypesPage
{
    public const string ResourcePath = "content/ContentTypes";
    public const string MenuPath = "/ext/ACLPlugins.Core.Foundation/" + ResourcePath;

    public static AppResource Create()
    {
        var page = new AppResource
        {
            Code = "ContentTypes",
            Name = "模型定义",
            Category = "系统管理",
            MenuIcon = "fluent:content-view-24-regular",
            Path = ResourcePath,
            PageType = PageType.VuePage,
            CustomActions = { new PageAction("View", "查看模型定义") }
        };

        page.CustomActions.AddCommand<AddContentTypeHandler>();
        page.CustomActions.AddCommand<UpdateContentTypeHandler>();
        page.CustomActions.AddCommand<DeleteContentTypeHandler>();
        page.CustomActions.AddCommand<AddContentGroupHandler>();
        page.CustomActions.AddCommand<EditContentGroupHandler>();
        page.CustomActions.AddCommand<DeleteContentGroupHandler>();
        page.CustomActions.AddCommand<AddContentFieldHandler>();
        page.CustomActions.AddCommand<UpdateContentFieldHandler>();
        page.CustomActions.AddCommand<DeleteContentFieldHandler>();
        page.CustomActions.AddCommand<ConfigureContentFieldHandler>();

        return page;
    }
}
