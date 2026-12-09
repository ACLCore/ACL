using ACLPlugins.Abstractions;

[assembly: Manifest(
    Id = "Core.Menus",
    Name = "动态菜单与导航",
    Description = "多端侧栏导航、菜单树结构定义与权限过滤渲染",
    Author = "ACL Team",
    Version = "1.0.0",
    IsCore = true,
    Order = 4,
    Tags = new[] { "System", "菜单管理", "界面导航" },
    Dependencies = new[] { "Core.Foundation" }
)]
