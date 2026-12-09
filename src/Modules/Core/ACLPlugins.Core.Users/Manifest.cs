using ACLPlugins.Abstractions;

[assembly: Manifest(
    Id = "Core.Users",
    Name = "用户中心",
    Description = "系统用户管理、身份认证、密码加密与会话状态维护",
    Author = "ACL Team",
    Version = "1.0.0",
    IsCore = true,
    Order = 2,
    Tags = new[] { "System", "用户中心", "安全认证" },
    Dependencies = new[] { "Core.Foundation" }
)]
