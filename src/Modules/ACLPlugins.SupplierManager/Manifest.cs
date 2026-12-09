using ACLPlugins.Abstractions;

[assembly: Manifest(
    Id = "SupplierManager",
    Name = "供应商主数据",
    Description = "供应商、地址与供应物料关系，供采购 / QMS / WMS 共用引用",
    Author = "ACL Team",
    Version = "1.0.0",
    Order = 12,
    Tags = new[] { "MDM", "供应商", "主数据" },
    Dependencies = new[] { "Core.Foundation", "Material" }
)]
