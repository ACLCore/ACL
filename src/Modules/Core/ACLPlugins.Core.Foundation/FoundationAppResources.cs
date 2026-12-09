using System.Collections.Generic;
using ACLPlugins.Core;
using ACLPlugins.Core.Foundation.Content.Definitions;
using ACLPlugins.Abstractions;
using ACL.SharedEntities;

namespace ACLPlugins.Core.Foundation
{
    /// <summary>
    /// 核心基础模块系统资源与菜单定义 (实现 IAppResourceProvider 接口)
    /// </summary>
    public class FoundationAppResources : IAppResourceProvider
    {
        public IEnumerable<AppResource> GetResources()
        {
            return new List<AppResource>
            {
                new AppResource
                {
                    Code = "CodeRule",
                    Name = "编码规则",
                    Category = "系统管理",
                    MenuIcon = "fluent:number-symbol-24-regular",
                    Path = "/view/CodeRule",
                    EntityType = typeof(ACL.SharedEntities.CodeRule)
                },

                new AppResource
                {
                    Code = "MeasureUnit",
                    Name = "计量单位",
                    Category = "基础数据",
                    MenuIcon = "fluent:ruler-24-regular",
                    EntityType = typeof(MeasureUnit)
                },

                new AppResource
                {
                    Code = "PageConfig",
                    Name = "页面业务配置",
                    Category = "基础数据",
                    MenuIcon = "fluent:options-24-regular",
                    Path = "/view/PageConfig",
                    EntityType = typeof(global::ACL.SharedEntities.PageConfig.PageConfig)
                },

                new AppResource
                {
                    Code = "GeneralSettings",
                    Name = "基础设置",
                    Category = "系统管理",
                    MenuIcon = "fluent:settings-24-regular",
                    Path = "/system/settings",
                    PageType = PageType.BlazorPage
                },

                new AppResource
                {
                    Code = "SysAttachment",
                    Name = "全部附件",
                    Category = "系统管理",
                    MenuIcon = "fluent:attach-24-regular",
                    Path = "/view/SysAttachment",
                    EntityType = typeof(SysAttachment)
                },

                ContentTypesPage.Create(),

                new AppResource
                {
                    Code = "ContentItems",
                    Name = "模型数据",
                    Category = "系统管理",
                    MenuIcon = "fluent:database-24-regular",
                    Path = "/data-model/data",
                    PageType = PageType.BlazorPage,
                    CustomActions =
                    {
                        new PageAction("View", "查看模型数据"),
                        new PageAction("Add", "新增"),
                        new PageAction("Save", "修改"),
                        new PageAction("Delete", "删除")
                    }
                },

                new AppResource
                {
                    Code = "Taxonomy",
                    Name = "层级分类",
                    Category = "系统管理",
                    MenuIcon = "fluent:organization-24-regular",
                    Path = "/view/Taxonomy",
                    EntityType = typeof(ACL.SharedEntities.Taxonomy)
                },

                new AppResource
                {
                    Code = "TaxonomyTerm",
                    Name = "层级节点",
                    Category = "系统管理",
                    MenuIcon = "fluent:branch-fork-24-regular",
                    Path = "/view/TaxonomyTerm",
                    EntityType = typeof(TaxonomyTerm)
                }
            };
        }
    }
}
