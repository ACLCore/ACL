using System.Collections.Generic;
using ACL.SharedEntities;
using ACLPlugins.Abstractions;
using ACLPlugins.Core;

namespace ACLPlugins.Material
{
    public class MaterialAppResources : IAppResourceProvider
    {
        public IEnumerable<AppResource> GetResources()
        {
            return new List<AppResource>
            {
                new AppResource
                {
                    Code = "MItem",
                    Name = "物料",
                    Category = "基础数据",
                    MenuIcon = "fluent:box-24-regular",
                    EntityType = typeof(MItem)
                },
                new AppResource
                {
                    Code = "MItemCategory",
                    Name = "物料分类",
                    Category = "基础数据",
                    MenuIcon = "fluent:folder-24-regular",
                    EntityType = typeof(MItemCategory)
                },
                new AppResource
                {
                    Code = "MItemPropertyDefinition",
                    Name = "物料属性定义",
                    Category = "基础数据",
                    MenuIcon = "fluent:text-column-two-left-24-regular",
                    EntityType = typeof(MItemPropertyDefinition)
                }
            };
        }
    }
}
