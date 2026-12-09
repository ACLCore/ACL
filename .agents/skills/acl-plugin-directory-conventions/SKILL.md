---
name: acl-plugin-directory-conventions
description: ACLPlugins 框架中业务插件模块 (Plugin Module) 标准目录结构与文件存放规范指南。定义了单功能与多功能/多领域的标准工程树、命名规范、Resource 放置规则及反射自动装配机制。当新建、重构或整理插件模块目录时必须遵循此规范。
---

# ACLPlugins 框架业务插件标准目录结构指南

本指南定义了 ACLPlugins 框架中业务插件工程（Plugin Module）的标准目录组织规范与文件存放约定。

---

## 1. 核心设计原则

1. **顶层入口在根目录**：实现 `IAppResourceProvider` 的资源类（如 `SupplierAppResources.cs`）与 `Module.cs` 必须存放在插件工程根目录下。
2. **PageView 放在 `Pages/`**：主实体、从属子实体、以及同一实体的记录页/部件，都是 `PageView<T>`，统一放 `Pages/`（或功能子目录下的 `Pages/`）。默认同实体一张列表页；多页用不同 `ViewCode`，见 `acl-plugin-viewcode-part`。
3. **零配置自动扫描**：后端元数据引擎通过程序集反射全量扫描 `PageView` / `PageViewConfig` 与 `DataSource<T>` / `TreeDataSource<T>`，**不感知文件路径**，因此所有 PageView 文件可放在任意子目录下而不影响运行时行为。
4. **职责层按需生长**：按职责选择对应目录（`Pages/`、`Services/`、`Controllers/`、`Commands/`、`Models/`），每个目录内允许按业务子领域建子目录。
5. **功能高内聚**：多功能复合模块按功能子领域（Feature Folders）在顶层建平级目录，内部再按职责分层。

---

## 2. 目录职责定义

| 目录 | 存放内容 |
| :--- | :--- |
| **Pages/** | `PageView<T>` / `PageViewConfig<T>` 实体 UI 定义；东西多时可建子目录（如 `Pages/Supplier/`）。数据源（`DataSource<T>` / `TreeDataSource<T>`）放 `Pages/Lookups/` |
| **Services/** | 业务服务接口与实现、种子数据服务；复杂时可建子目录（如 `Services/Identity/`、`Services/Algorithms/`） |
| **Controllers/** | 自定义 API 端点（`ApiEndpoint` 子类），仅用于非 DataOperations 标准接口的业务端点 |
| **Commands/** | `ICommandHandler` 后端命令处理器 |
| **Models/** | 插件内部专用 DTO、ViewModel、对话框模型（非 ORM 实体；全局共享实体在 `ACL.SharedEntities`） |
| **wwwroot/commands/** | 前端 JS 命令文件（`{Action}Command.js`） |
| **根目录 `SKILL.md`** | 可选。运行时 AI 助手的业务手册（`toolPrefix` 对齐 `[AiTool]` 的 area）。不要每个插件都建；规范见独立 skill `acl-plugin-ai-copilot` |

---

## 3. 模式一：标准单业务模块 (Standard Single-Domain Module)

适用于围绕 1 个主实体及其从属子表构建的模块（如 `SupplierManager`）。

```text
ACLPlugins.SupplierManager/                      <-- 工程根目录 (DLL)
├── Localization/                             <-- 本地化词条
│   └── en-US.po
├── Pages/                                    <-- 实体 UI & 规则页面层
│   ├── Lookups/                              <-- DataSource<T> / TreeDataSource<T> 数据源
│   │   ├── SupplierDataSource.cs
│   │   └── SupplierMaterialDataSource.cs
│   ├── SupplierPageView.cs                   <-- 主实体 PageView
│   ├── SupplierAddressPageView.cs            <-- 明细/子实体 1 PageView
│   └── SupplierMaterialPageView.cs           <-- 明细/子实体 2 PageView
├── wwwroot/                                  <-- 前端静态资源
├── ACLPlugins.SupplierManager.csproj
├── config.json
├── Manifest.cs
├── SupplierAppResources.cs                   <-- 顶层资源入口 (实现 IAppResourceProvider)
├── SupplierManagerModule.cs                  <-- 模块入口
├── SupplierMenuRegistrar.cs                  <-- 侧栏菜单注册 (实现 IMenuRegistrar)
└── version.json
```

**按需扩展：** 当某个层的文件变多时，可在该层内建业务子目录：

```text
Pages/
├── Supplier/
│   ├── SupplierPageView.cs
│   └── SupplierAddressPageView.cs
└── Evaluation/
    └── EvaluationPageView.cs

Services/
├── Integration/
│   └── ErpSyncService.cs
└── Algorithms/
    └── EvaluationScoreAlgorithm.cs
```

---

## 4. 模式二：多功能 / 多领域复合模块 (Multi-Feature Module)

适用于包含多个独立/平行功能的大型业务模块（如 `ACLPlugins.Core.Foundation`）。顶层先按功能竖切，每个功能内部再按职责分层。

```text
ACLPlugins.Core.Foundation/                      <-- 插件工程根目录
├── CodeRule/                                 <-- 功能 1：编码规则管理
│   ├── Controllers/
│   │   └── CodeRuleController.cs
│   ├── Pages/
│   │   ├── Lookups/
│   │   │   └── NumberSegmentDataSource.cs
│   │   ├── CodeRulePageView.cs
│   │   └── CodeRuleDetailPageView.cs
│   └── Services/
│       ├── Algorithms/
│       │   ├── FixedTextAlgorithm.cs
│       │   ├── LuhnCheckAlgorithm.cs
│       │   ├── SequenceAlgorithm.cs
│       │   └── TimeAlgorithm.cs
│       ├── CodeRuleService.cs
│       ├── DbSequenceProvider.cs
│       └── InMemorySequenceProvider.cs
├── MetadataEngine/                           <-- 功能 2：元数据引擎
│   ├── Controllers/
│   │   ├── DataSourceController.cs
│   │   └── MetadataController.cs
│   └── Services/
│       ├── DynamicDataService.cs
│       └── IDynamicDataService.cs
├── PageConfig/                               <-- 功能 3：页面配置
│   ├── Commands/
│   │   └── PageConfigDrawerHandler.cs
│   ├── Controllers/
│   │   └── PageConfigController.cs
│   ├── Models/
│   │   └── PageConfigDrawerModel.cs
│   ├── Pages/
│   │   └── PageConfigPageView.cs
│   └── Services/
│       └── PageConfigService.cs
├── Security/                                 <-- 功能 4：权限目录服务
│   └── Services/
│       ├── ModuleCatalogAdminService.cs
│       └── PermissionCatalogService.cs
├── SystemSettings/                           <-- 功能 5：系统设置
│   ├── Models/
│   │   └── GeneralSiteSettings.cs
│   └── Pages/
│       ├── SiteSettingsSectionEditor.razor
│       └── SystemSettingsPage.razor
├── FoundationAppResources.cs
├── FoundationMenuRegistrar.cs
├── FoundationModule.cs                       <-- 模块入口
└── Manifest.cs
```

---

## 5. 命名契约 (Naming Conventions)

| 领域对象 | 命名契约 | 示例 | 存放目录 |
| :--- | :--- | :--- | :--- |
| **模块入口** | `{Module}Module.cs` | `SupplierManagerModule.cs` | 工程根目录 `/` |
| **资源菜单** | `{Module}AppResources.cs` | `SupplierAppResources.cs` | 工程根目录 `/` |
| **实体页面视图** | `{Entity}PageView.cs` | `SupplierPageView.cs` | `Pages/` 目录 |
| **数据源** | `{Entity}DataSource.cs` | `SupplierDataSource.cs` | `Pages/Lookups/` 目录 |
| **业务命令 Handler** | `{Action}Handler.cs` | `SyncErpHandler.cs` | `Commands/` |
| **自定义 API 端点** | `{Domain}Controller.cs` | `ModuleManagerController.cs` | `Controllers/` |
| **内部 DTO / Model** | `{Name}Dto.cs` / `{Name}Model.cs` | `BatchSaveDto.cs` | `Models/` |
| **前端扩展** | `{Action}Command.js` | `SyncErpCommand.js` | `wwwroot/commands/` |

---

## 6. `IAppResourceProvider` 实现示例

```csharp
public class SupplierAppResources : IAppResourceProvider
{
    public IEnumerable<AppResource> GetResources()
    {
        return new List<AppResource>
        {
            new AppResource
            {
                Code = "Supplier",
                Name = "供应商管理",
                Category = "业务数据",
                MenuIcon = "fluent:store-24-regular",
                EntityType = typeof(Supplier)
            }
        };
    }
}
```

---

## 7. 反射自动扫描说明

框架元数据引擎在启动时通过 **程序集反射** 全量扫描以下类型，与文件路径完全无关：

- 所有 `PageView<T>` / `PageViewConfig<T>` 子类 → 自动注册为页面视图
- 所有 `DataSource<T>` / `TreeDataSource<T>` 子类 → 自动注册为字段数据源
- 所有 `ICommandHandler` 实现 → 自动注册为命令处理器

因此，只要保持 namespace 声明正确、类可被编译器看到，**目录深度与子目录名称不影响任何运行时行为**。
