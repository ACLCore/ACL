using System.Collections.Generic;
using ACL.SharedEntities;
using ACLPlugins.Abstractions;
using ACLPlugins.Core;

namespace ACLPlugins.SupplierManager
{
    public class SupplierAppResources : IAppResourceProvider
    {
        public IEnumerable<AppResource> GetResources()
        {
            return new List<AppResource>
            {
                new AppResource
                {
                    Code = "Supplier",
                    Name = "供应商",
                    Category = "基础数据",
                    MenuIcon = "fluent:vehicle-truck-24-regular",
                    EntityType = typeof(Supplier)
                }
            };
        }
    }
}
