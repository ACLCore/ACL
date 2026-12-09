using System.Collections.Generic;
using ACLPlugins.Core;

namespace ACLPlugins.Core.Foundation
{
    /// <summary>
    /// Foundation 默认侧栏：基础数据（计量单位）；系统设置（基础设置、页面业务配置、编码规则）；数据模型（模型定义、层级分类）。
    /// </summary>
    public sealed class FoundationMenuRegistrar : IMenuRegistrar
    {
        public bool AutoRegisterMenus => true;

        public IEnumerable<MenuRegistration> GetMenus()
        {
            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.UnitsModuleCode,
                Title = "计量单位",
                ParentCode = CustomMenuCatalog.MasterDataRootCode,
                Path = "/view/MeasureUnit",
                IconClass = "fluent:ruler-16-regular",
                IsSystem = false,
                SortOrder = 0,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.GeneralSettingsModuleCode,
                Title = "基础设置",
                ParentCode = CustomMenuCatalog.SystemSettingsFolderCode,
                Path = "/system/settings",
                IconClass = "fluent:settings-16-regular",
                IsSystem = true,
                SortOrder = 0,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.PageConfigModuleCode,
                Title = "页面业务配置",
                ParentCode = CustomMenuCatalog.SystemSettingsFolderCode,
                Path = "/view/PageConfig",
                IconClass = "fluent:options-16-regular",
                IsSystem = true,
                SortOrder = 1,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.CodeRuleModuleCode,
                Title = "编码规则",
                ParentCode = CustomMenuCatalog.SystemSettingsFolderCode,
                Path = "/view/CodeRule",
                IconClass = "fluent:number-symbol-16-regular",
                IsSystem = true,
                SortOrder = 2,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.AttachmentsModuleCode,
                Title = "全部附件",
                ParentCode = CustomMenuCatalog.SystemSettingsFolderCode,
                Path = "/view/SysAttachment",
                IconClass = "fluent:attach-16-regular",
                IsSystem = true,
                SortOrder = 3,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.DataModelFolderCode,
                Title = "数据模型",
                ParentCode = CustomMenuCatalog.SystemRootCode,
                IconClass = "fluent:database-16-regular",
                IsSystem = true,
                SortOrder = 3,
                Expanded = true,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.ModelDefinitionModuleCode,
                Title = "模型定义",
                ParentCode = CustomMenuCatalog.DataModelFolderCode,
                Path = Content.Definitions.ContentTypesPage.MenuPath,
                IconClass = "fluent:content-view-24-regular",
                IsSystem = true,
                SortOrder = 0,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.TaxonomyModuleCode,
                Title = "层级分类",
                ParentCode = CustomMenuCatalog.DataModelFolderCode,
                Path = "/view/Taxonomy",
                IconClass = "fluent:organization-16-regular",
                IsSystem = true,
                SortOrder = 1,
                AutoRegisterMenus = true
            };
        }
    }
}
