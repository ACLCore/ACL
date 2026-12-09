using System.Collections.Generic;
using ACLPlugins.Core;

namespace ACLPlugins.SupplierManager
{
    /// <summary>
    /// 基础数据 → 供应商。
    /// </summary>
    public sealed class SupplierMenuRegistrar : IMenuRegistrar
    {
        public bool AutoRegisterMenus => true;

        public IEnumerable<MenuRegistration> GetMenus()
        {
            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.SupplierModuleCode,
                Title = "供应商",
                ParentCode = CustomMenuCatalog.MasterDataRootCode,
                Path = "/view/Supplier",
                IconClass = "fluent:vehicle-truck-16-regular",
                IsSystem = false,
                SortOrder = 10,
                AutoRegisterMenus = true
            };
        }
    }
}
