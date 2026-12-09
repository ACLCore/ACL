using System.Collections.Generic;
using ACLPlugins.Core;

namespace ACLPlugins.Material
{
    /// <summary>
    /// 基础数据 → 物料、物料分类。
    /// </summary>
    public sealed class MaterialMenuRegistrar : IMenuRegistrar
    {
        public bool AutoRegisterMenus => true;

        public IEnumerable<MenuRegistration> GetMenus()
        {
            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.MItemModuleCode,
                Title = "物料",
                ParentCode = CustomMenuCatalog.MasterDataRootCode,
                Path = "/view/MItem",
                IconClass = "fluent:box-16-regular",
                IsSystem = false,
                SortOrder = 1,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.MItemCategoryModuleCode,
                Title = "物料分类",
                ParentCode = CustomMenuCatalog.MasterDataRootCode,
                Path = "/view/MItemCategory",
                IconClass = "fluent:folder-16-regular",
                IsSystem = false,
                SortOrder = 2,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.MItemPropertyDefinitionModuleCode,
                Title = "物料属性定义",
                ParentCode = CustomMenuCatalog.MasterDataRootCode,
                Path = "/view/MItemPropertyDefinition",
                IconClass = "fluent:text-column-two-left-16-regular",
                IsSystem = false,
                SortOrder = 3,
                AutoRegisterMenus = true
            };
        }
    }
}
