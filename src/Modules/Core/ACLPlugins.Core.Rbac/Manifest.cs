using ACLPlugins.Abstractions;

[assembly: Manifest(
    Id = "Core.Rbac",
    Name = "基于角色的访问控制",
    Description = "访问控制、权限策略、角色授权、用户角色分配与权限快照",
    Author = "ACL Team",
    Version = "1.0.0",
    IsCore = true,
    Order = 3,
    Tags = new[] { "访问控制", "RBAC", "安全权限","系统" },
    Dependencies = new[] { "Core.Foundation", "Core.Users" }
)]
