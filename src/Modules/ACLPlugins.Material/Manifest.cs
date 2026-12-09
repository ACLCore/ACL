using ACLPlugins.Abstractions;

[assembly: Manifest(
    Id = "Material",
    Name = "物料主数据",
    Description = "物料与分类主数据，供 MES / QMS / WMS 共用引用",
    Author = "ACL Team",
    Version = "1.0.0",
    Order = 11,
    Tags = new[] { "MDM", "物料", "主数据" },
    Dependencies = new[] { "Core.Foundation" }
)]
