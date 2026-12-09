# ACLPlugins

[![CI](https://github.com/ACLCore/ACL/actions/workflows/ci.yml/badge.svg)](https://github.com/ACLCore/ACL/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-10%2B-512BD4)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](./LICENSE)

简体中文 | [English](./README.en.md)

一个基于 **.NET 10+** 的模块化、可热插拔企业应用开发平台，**不用前后端分离，启动一个程序即可完整运行（无需分别启动前端和后端）**，用于快速构建 **MES、MOM、WMS、QMS、ERP、APS** 等多组织制造与企业业务系统。

![ACLPlugins 产品演示](./docs/images/demo.gif)

## 和其他后台框架有什么不同？

| 对比维度 | 传统前后端分离后台框架 | ACLPlugins |
| --- | --- | --- |
| **不用前后端分离** | 需要分别维护并启动后端 API 和前端工程，额外配置 Nginx 与跨域，字段改动两边同步 | **启动一个程序即可运行**：无需分别启动前端和后端，单个进程同时托管接口、业务插件与前端页面，开箱即跑 |
| **前端技术栈** | 绑死单一前端框架（Vue 或 React），常规 CRUD 也要手写大量表单与列表页 | **常规 CRUD 零前端代码**；复杂定制页（看板、排程、大屏等）可在同一应用内自由混用 **Blazor / Vue / React** |
| **CRUD 与校验** | 实体、DTO、前端表单、后端接口、导入逻辑各写一遍校验，改字段容易漏 | **校验只写一次**：实体规则声明后，前端表单、保存接口、批量导入自动统一生效 |
| **菜单与权限** | 手工在管理后台点配或维护 SQL 初始化脚本，多环境部署极易漏配 | **菜单代码配置**：通过 `IMenuRegistrar` 与 `PageView<T>` 声明菜单与按钮权限，插件启停自动同步 |
| **模块化与交付** | 仅代码分目录，改一个业务模块往往整站重新编译部署 | **真插件热插拔**：业务模块间零直接引用，支持独立编译、动态加载与在线启停替换 |
| **实体与建表** | 需手写 DTO/表结构映射，部署前手工建库并维护多套 SQL 建表/迁库脚本 | **纯净 `partial` 实体 + 插件装载自动建表**：源生成器自动提供脏追踪、主从子表懒加载与唯一/必填规则；**插件一装载，数据库与业务表自动创建并增量补列**，支持 5 大主流库（SQLite / PostgreSQL / SQL Server / MySQL / Oracle）零手写 SQL，并内置编译期护栏防跨库陷阱（如 Oracle `IN` 超 1000 项） |
| **多语言国际化** | 前端翻译 JSON 与后端提示各自维护，新增业务模块需人工同步多处词条 | **内置 PO 多语言体系**：菜单、列头、表单、校验提示与枚举值统一按插件目录自动加载 `.po` 翻译，支持运行期一键切换中/英及多语言扩展 |
| **多组织与扩展** | 需自行封装数据隔离与缓存切换 | 内置多组织树与行级数据隔离；单机零依赖启动，生产通过内置 Redis 模块平滑扩展多节点 |
| **AI 辅助开发** | 缺少统一约束，AI 生成代码容易风格割裂 | 内置 `.agents/skills/acl-*` 开发规范，Claude / Cursor / Antigravity 可直接按规范生成可用插件 |

## 界面预览（内置多语言一键切换）

| 简体中文 | English |
| --- | --- |
| ![插件生态治理中心（中文）](./docs/images/plugins-zh.png) | ![Plugin Ecosystem Center (EN)](./docs/images/plugins-en.png) |
| **插件热插拔治理中心（中文）** | **Plugin Ecosystem Center (English)** |
| ![用户管理（中文）](./docs/images/users-zh.png) | ![Users (EN)](./docs/images/users-en.png) |
| **用户管理与安全设置（中文）** | **Users & Security Settings (English)** |
| ![角色权限管理（中文）](./docs/images/roles-zh.png) | ![Roles (EN)](./docs/images/roles-en.png) |
| **角色与多组织权限管理（中文）** | **Roles & Multi-Org RBAC (English)** |
| ![供应商主数据（中文）](./docs/images/preview-zh.png) | ![Suppliers (EN)](./docs/images/preview-en.png) |
| **零前端代码 CRUD 业务页（中文）** | **Zero-Frontend CRUD Page (English)** |

## 写一个业务模块有多简单？

### 1. 定义实体：校验只写一次，插件装载即自动建表

继承 `BaseEntity` 并使用 `partial` 托管属性（由编译期 Source Generator 自动生成列元数据、脏追踪与主从懒加载），在实体上直接声明必填、防重（`[NotDuplicate]`）与业务规则。**插件装载后，数据库和对应数据表会自动创建（新增字段也会自动补列），完全不用手写建表 SQL：**

```csharp
[Table("CSM_SUPPLIER")]
[BusinessRules(typeof(SupplierRules))]
public partial class Supplier : BaseEntity
{
    [Required, MaxLength(40)]
    [NotDuplicate(ErrorMessage = "供应商编码不能重复")]
    public partial string Code { get; set; }

    [Required, MaxLength(240)]
    public partial string Name { get; set; }

    public partial SupplierStatus Status { get; set; }

    // 主从子表按类型自动推断并支持懒加载
    public partial List<SupplierAddress> AddressList { get; set; }
}
```

### 2. 声明页面：零前端代码生成完整 CRUD

只需一个 `PageView<T>` 类即可拥有列表、查询、新增/修改弹窗、主从子表、导入导出与按钮权限，实体上写的校验规则在表单、保存接口和批量导入中自动统一生效：

```csharp
public class SupplierPageView : PageView<Supplier>
{
    protected override void OnGlobal()
    {
        View.DomainName("供应商");
        View.SetEditMode(EditMode.Dialog);
        View.ConfigureToolbar(t =>
        {
            t.AddCreateCommand();
            t.AddEditCommand();
            t.AddDeleteCommand();
            t.AddExportCommand();
            t.AddImportCommand();
        });
    }

    protected override void OnList()
    {
        View.BindProperty(p => p.Code).Header("供应商编码");
        View.BindProperty(p => p.Name).Header("供应商名称");
        View.BindProperty(p => p.Status).Header("状态").AsDropdown();
    }
}
```

### 3. 菜单：通过代码配置，跟着插件走

无需在数据库或后台界面手工维护菜单脚本，插件启用时自动注册，停用时自动隐藏：

```csharp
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
            SortOrder = 10,
            AutoRegisterMenus = true
        };
    }
}
```

### 4. 多语言：源码直写中文，按插件放 `.po` 自动生效

无需在代码里维护一堆 `supplier.code.label` 常量 Key——直接在实体、`PageView<T>`、菜单和校验提示里写中文原文，每个插件在自己的 `Localization/{culture}.po`（如 `Localization/en-US.po`）中提供翻译即可：

```po
# src/Modules/ACLPlugins.SupplierManager/Localization/en-US.po
msgid "供应商"
msgstr "Suppliers"

msgid "供应商编码"
msgstr "Supplier Code"
```

插件装载时框架自动合并各插件与宿主的 `.po` 词库，并通过 `/api/i18n/catalog` 统一提供给 Blazor / Vue / React 页面（未翻译词条自动回退原文，左下角一键切换语言；新增其他语种只需补充对应 `.po` 文件，零代码改动）。

### 5. 定制页面：Blazor / Vue / React 自由选择

需要做排程甘特图、车间看板或复杂交互页时，不用另起一套前端项目——直接在插件中挂载 **Blazor 组件**，或通过 `/ext` 扩展宿主挂载 **Vue / React** 页面，自动复用统一登录态、权限与弹窗/消息能力。

## 快速启动

环境要求：[.NET 10 SDK](https://dotnet.microsoft.com/download)（默认使用 SQLite，无需提前安装数据库或 Redis）。

### 方式一：命令行一键启动

```bash
# 1. 拉取代码（国内推荐 Gitee 浅克隆，几秒下完）
git clone --depth 1 https://gitee.com/ACLCore/acl.git
# 或 GitHub: git clone --depth 1 https://github.com/ACLCore/ACL.git
cd acl

# 2. 直接启动宿主（会自动并行编译所有内置插件，无需单独编译解决方案）
dotnet run --project src/ACLPlugins.Host/ACLPlugins.Host.csproj --launch-profile http
```

### 方式二：Visual Studio / Rider 直接按 F5

1. 打开 `src/ACLPlugins.slnx`
2. 将 `ACLPlugins.Host` 设为启动项目，**直接按 `F5` 运行**（构建 Host 时会自动并行编译所有内置插件到 `plugins/`）

### 访问与体验

- 启动后浏览器访问 `http://localhost:5252`（首次启动会自动创建 SQLite 数据库、建表并初始化种子数据与菜单）
- 开发环境登录页提供一键体验卡片（默认超级管理员：`acl` / `Acl@2027`）
- 如需切换 PostgreSQL / SQL Server / MySQL / Oracle，按 [appsettings.Development.json](./src/ACLPlugins.Host/appsettings.Development.json) 内的注释修改 `ConnectionConfigs` 后重启即可自动建库建表
- 生产级多节点容器部署（PostgreSQL + Redis 哨兵 + RabbitMQ + Nginx）详见 [deploy/docker/README.md](./deploy/docker/README.md)

## 目录结构

```text
src/
├── ACLPlugins.Host/                # 单体 Web 宿主（统一托管 Blazor / Vue / React 页面与 API）
├── Framework/                      # 平台底座（实体内核、校验规则、数据访问、元数据 UI、热加载、Redis）
├── Modules/
│   ├── Core/                       # 核心插件（基础支撑、用户认证、RBAC 权限、菜单管理）
│   ├── ACLPlugins.ModuleManager/   # 模块与权限目录治理
│   ├── ACLPlugins.Material/        # 物料主数据插件（物料、分类、自定义属性扩展）
│   └── ACLPlugins.SupplierManager/ # 供应商主数据插件（主从子表、弹窗、跨模块 Lookup、导入导出）
└── Tests/                          # 单元测试与插件隔离测试
docs/手册/                          # 开发者与用户使用手册（VitePress）
.agents/skills/                     # 面向 AI 编程助手的开发规范
```

## 文档与规范

- 开发者手册与用户手册位于 `docs/手册/`
- 架构设计决定位于 `docs/设计决定/`
- AI 编程规范位于 `.agents/skills/acl-*`

## 交流与商业支持

- **问题反馈与交流**：欢迎通过 [GitHub Issues](https://github.com/ACLCore/ACL/issues) 与 [Discussions](https://github.com/ACLCore/ACL/discussions) 提问、提建议或提交 PR。
- **商业插件与企业支持**：社区版底座永久采用 MIT 开源。如需制造与企业级商业插件（QMS 质量管理、WMS 仓储、工厂建模、可视化工作流、打印引擎、AI 业务助手等）或企业级技术支持与定制交付，请联系 **佛山生菜科技**：`acl@zliu.cn`。

## 许可证

社区版采用 **MIT** 开源协议，详见 [LICENSE](./LICENSE)。
