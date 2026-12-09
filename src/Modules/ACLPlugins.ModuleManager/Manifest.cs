using ACLPlugins.Abstractions;

[assembly: Manifest(
    Id = "ModuleManager",
    Name = "模块管理中心",
    Description = "动态插件加载、模块扫描识别与权限目录装配",
    Author = "ACL Team",
    Version = "1.0.0",
    Order = 5,
    Tags = new[] { "System", "模块管理", "权限配置" },
    Dependencies = new[] { "Core.Foundation" }
)]
