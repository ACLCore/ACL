---
name: acl-plugin-framework
description: ACLPlugins 框架业务插件开发全套核心规范与避坑指南库。当开发 ACLPlugins 插件、创建业务实体、配置 PageView/UI、处理数据库 CRUD 与事务、实现主从关系与懒加载、配置 Lookup/Cascader、开发弹窗与命令、编写自定义前端(Blazor/Vue/React)、配置侧栏菜单或处理雪花ID时使用。
---

# ACLPlugins 框架开发规范总索引

框架核心开发口诀：**"底层建实体 → 插件写 PageView → 遇非标加 Controller"**。

---

## 专项规范导航（单一事实源，按任务直接读取对应独立 Skill）

| 领域 / 任务 | 对应独立 Skill | 核心关注点与关键字 |
| :--- | :--- | :--- |
| **新建业务插件** | `acl-plugin-new-module` | 6 大文件 Checklist、`.csproj`（`Core` + `UI.Web` + `Data`；内容引擎再加 `Content`）、Manifest、Startup、`config.json`、`version.json`、`slnx` 挂载 |
| **工程目录结构** | `acl-plugin-directory-conventions` | `Pages/`、`Services/`、`Controllers/`、`Commands/`、`Models/`、`wwwroot/` 职责层定义 |
| **实体建模与定义** | `acl-plugin-entity-definition` | `BaseEntity`、零 ORM 耦合、`partial` 属性自动推断、`[Ref]` / `[Computed]`、`[BusinessRules]`、单文件软链接 |
| **实体关联与路径投影** | `acl-plugin-db-relationships` | 1:1、N:1、1:N 关系声明、`[ParentId]`、`[RefId]`、`[Ref]` 导航与跨表路径投影标量子查询 |
| **物料与单据字段扩展** | `acl-plugin-entity-extension` | 主数据列 vs 业务表(1:1同主键) vs 自定义属性、`IEntityPagePartContributor` |
| **数据库 CRUD、事务与 IN 规范** | `acl-plugin-db-crud` | `IRepository<T>`、`[HardDelete]`、`IUnitOfWorkManager`、`DataOperations.SaveAsync`、`SqlInList` 与编译期禁用 `.In(list)` |
| **PageView 列表、查询与导出** | `acl-plugin-entity-module` | `PageView<T>`、查询与重算钩子唯一职责边界、`.DisplayFrom` 列表与导出对齐、`SetEditMode` |
| **ViewCode / 另一张详情 / 部件** | `acl-plugin-viewcode-part` | `ContentView<T>`、`ViewCode`、`Silent`、`RouteKey`、`Layout`、`CommandResult.Open` |
| **Lookup / Cascader / DataSource** | `acl-plugin-lookup-ui` | `BindDataSource<T>()`、`AsLookup`、`AsCascader`、`DisplayFrom`、`Fill`、`DataSource<TResult>` |
| **命令里多选目录行** | `acl-plugin-lookup-picker` | `createLinkAppendCommand`（`context.select`）、`openSelectionDialog`、`.BindDataSource(...)`、子表追加多选 |
| **弹窗与命令系统** | `acl-plugin-dialog-commands` | Toast、Confirm、`<FluentDialogBody>` + `IDialogService`、`ICommandHandler` |
| **自定义前端页面开发** | `acl-plugin-ui-dev` | Blazor/Vue/React 定制页、`/ext` 路由、`AppResource`、`wwwroot` 约定；Blazor 定制页要引 `ACLPlugins.UI.Web` |
| **Blazor AclTable** | `acl-plugin-acltable-blazor` | Blazor 自定义页挂 `AclTable`（程序集 `ACLPlugins.UI.Web`，命名空间仍 `ACLPlugins.Core.Components`）、列、事件、`SetDataAsync` |
| **行内计算与条件样式** | `acl-plugin-inline-calc-style` | `BindComputed`、`WithClientScript`、`AddRowStyleRule`、`StyleWhen`、保存重算 |
| **侧栏菜单 Code 规范** | `acl-menu-code-conventions` | 四层模型（SuperRoot / Root / Folder / Module）、`CustomMenuCatalog` |
| **雪花 ID 全链路规范** | `acl-snowflake-id-conventions` | 前端 JS 永远保持 `String`、禁止 `Number(id)` / `parseInt(id)` |
| **CSS Token 与样式规范** | `acl-css-token-conventions` | 禁止硬编码色值、ACL Token、Web Components v3 标签 |
| **运行时 AI / [AiTool]** | `acl-plugin-ai-copilot` | 助手 SystemPrompt、插件根 `SKILL.md`、`[AiTool]` 命名 |
| **分布式缓存、锁、事件与 Redis** | `acl-plugin-distributed` | `IDistributedCache`、`IDistributedLock`、`IEventPublisher`、`IRedisService`、单机/多实例切换与死信幂等 |

---

## 核心黄金法则速查 (Critical Invariants)

1. **实体纯净、路径投影与计算分工**：
   - 实体置于 `ACL.SharedEntities`，声明为 `partial class`，禁止引入 ORM 专属特性；普通列直接写 `public partial T Prop { get; set; }`，外键标 `[ParentId]` / `[RefId]`，子列表写 `public partial List<TChild> Details { get; }`。
   - **跨表取单值字段一律用 `[Ref(nameof(Nav), nameof(Nav.Field))]`**（自动支持列表展示、筛选、排序、Excel 导出）；**本行公式计算用 `[Computed]`**。禁止在 `PageView.OnFetchedAsync` 中手写 `ids.Contains` 重复查询已有路径投影的字段。
   - 保存校验写在实体上：字段特性 + `[BusinessRules(typeof(XxxRules))]`。
2. **零通配符软链接引用**：
   - 模块 `.csproj` 严禁使用 `*.cs` 通配符或 `projitems`，按文件逐个显式 `<Compile Include="..." Link="..." />`。
3. **查询与 IN 列表上限铁律**：
   - 编译期已通过 `BannedSymbols.txt`（`RS0030`）禁止调用 SqlSugar 的 `.In(list)`。
   - 跨表存在性过滤优先用 `SqlFunc.Subqueryable<T>().Any()` / `.NotAny()`；树节点路径过滤直接用 `IdPath.StartsWith(path)`，禁止先查 Id 列表再 `Contains`。
   - 确需对离散集合查库时：LINQ 表达式用 `list.Contains(x.Id)` 或 `SqlInList.ContainsExpression`；原生 SQL 用 `SqlInList.Split`（分批 900）或 `SqlInList.Render`（单句 ≤ 2000 参数），参数创建走 `SqlParameters.Create`。
4. **Lookup 绑定与导出所见即所得**：
   - 选择器统一用 `.BindDataSource<TSource>().AsLookup()`（或 `.AsCascader()` / `.AsDropdown()`），回填用 `.Fill<TRow>(f => f.Set(...))`。
   - 外键或集合列声明了 `.DisplayFrom(p => p.NameProp)` 时，前端表格和后端 Excel 导出均直接输出 `DisplayFrom` 属性值。
5. **仓储与事务**：
   - 写操作走 `IRepository<T>`，多表事务用 `IUnitOfWorkManager.BeginScopeAsync`，主从级联保存用 `DataOperations.SaveAsync`。`ISqlSugarClient` 仅限只读查询。
6. **雪花 ID 与 CSS Token**：
   - 前端雪花 ID 全链路保持 `String`；样式一律使用 `--acl-*` CSS Token。
