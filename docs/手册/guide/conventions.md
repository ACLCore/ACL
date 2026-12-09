---
title: 数据内核与架构约束
description: ISqlDialect 五库方言、Seal 懒导航、组织隔离基类。
outline: [2, 3]
---

# 数据内核与架构约束

三道底层约束：**多数据库方言内核（`ISqlDialect`）**、**懒导航作用域与出线封闭图（Seal）**、**多级组织隔离实体基类**。边界规则都有自动化架构测试守卫（基线只减不增）；违反会被测试拦截（例如在业务模块里手写 `DbType` 分支，或绕过数据操作访问未封闭的懒导航）。

## 1. 多数据库方言内核（五库统一支持）

框架正式支持五种关系型数据库：**SQLite、SQL Server、MySQL、PostgreSQL、Oracle**（详见设计决定 `0004`）。

表名、列名、索引名写出的大小写按配置 Database:IdentifierCase（Upper、U 或 Lower、L，没写时用大写）。没有的表新建并建索引。已经有的表补缺的列，并补上 `[NotDuplicate]` 声明的唯一索引（同组多列是一条联合唯一索引）；其它索引不补，不改列的类型。认已有表用库自己的比较，不另加排序规则（设计决定 `0004`）。各库仍有自己的标识符引号（`""`、`[]`、`` ` ``）、布尔字面量（`true/false` 或 `1/0`）和 DDL。这些差异收敛在框架数据内核（`ACLPlugins.Data.Dialects` 的 `ISqlDialect`）里：

```mermaid
flowchart LR
  Plugin["业务插件<br/>IRepository · LINQ"] --> Kernel["数据内核<br/>ISqlDialect · SchemaBuilder · SqlInList"]

  subgraph Engines["数据库引擎"]
    direction TB
    SQLite["SQLite"]
    SqlServer["SQL Server"]
    MySql["MySQL"]
    Pg["PostgreSQL"]
    Oracle["Oracle"]
  end

  Kernel --> SQLite & SqlServer & MySql & Pg & Oracle

  classDef app fill:#e7f0f6,stroke:#3d6f91,color:#16324a
  classDef kernel fill:#eef6ef,stroke:#4f7a58,color:#16324a
  classDef db fill:#f6eee7,stroke:#9a6b45,color:#16324a
  class Plugin app
  class Kernel kernel
  class SQLite,SqlServer,MySql,Pg,Oracle db
```

### 必须遵守的数据层边界

| 场景 | 标准做法 | 严禁写法（架构测试拦截） |
|---|---|---|
| **常规业务查询** | 使用 `IRepository<T>`、LINQ 表达式或 `SqlFunc.Subqueryable<T>()` | 无故手写原生 SQL 字符串 |
| **软删除与布尔条件** | 在 LINQ 中写 `x.IsEnabled == true`，或在原生 SQL 中从 `ISqlDialect` 取布尔字面量 | 手写 `WHERE IsDeleted = 0`（PostgreSQL 中 `boolean = integer` 直接报错） |
| **离散集合 `IN` 查询** | LINQ 用 `list.Contains(x.Id)` 或 `SqlInList.ContainsExpression`；原生 SQL 用 `SqlInList.Split`（按 900 分批）或 `SqlInList.Render`，参数走 `SqlParameters.Create` | 直接调用 SqlSugar 的 `.In(list)`（已被 `BannedSymbols.txt` 编译期禁用） |
| **表结构演进与建索引** | 由内核按实体元数据补列，或调用 `SchemaBuilder.CreateIndex` | 在模块启动时写 `try { db.Ado.ExecuteCommand("ALTER TABLE...") } catch {}` |

## 2. 懒导航作用域与出线封闭图（Seal）

实体上的引用导航（`public partial BookCategory? Category { get; set; }`）与 1:N 从属子表（`public partial List<BookCopy> Copies { get; }`）有严格的作用域边界（详见设计决定 `0001` 与 `0003`）：

### 两个运行区域（Zone A 与 Zone B）

1. **Zone A（数据操作或加载器作用域内）**：
   - 在数据操作查询、保存管道或显式开启加载器的仓储作用域内，访问未加载的导航属性会按需触发懒加载，并自动套用当前组织与行级权限过滤。
   - 外键属性值变更时，实体会清除对应的已缓存导航引用，保持外键与引用双向同步。
2. **Zone B（HTTP 出线序列化期 — 封闭图 Seal）**：
   - 数据操作在查询结束、向 ASP.NET Core JSON 序列化器返回结果前，会对整棵实体对象图递归执行 **Seal（封闭）**。
   - 所有**未显式预加载**的 `IListProperty` 被固定封为空集合 `[]`；所有未显式预加载的 `IRefEntityProperty` 被固定封为 `null`。
   - 封闭过程绝不发起任何数据库查询，从而杜绝 JSON 序列化期间触发隐式 N+1 查询或绕过行级权限。

列表展示、筛选、排序与导出关联单值字段：一律在实体上声明跨表引用属性 `[Ref(nameof(Category), nameof(BookCategory.Name))]`（底层 `RegisterRefProperty`）。读管道由 `RefPropertyDataLoader` 为每列生成标量子查询（多跳在子查询内 `LEFT JOIN`；导出与子表按 `WHERE Id IN` 一次取齐），自动带入软删除与组织隔离条件，无需加载导航对象。

JSON 响应确需携带完整子集合：在 `PageView<T>.OnGlobal()` 中显式声明 `View.EagerLoad(p => p.Copies)`（`BindChildProperty` 只声明 UI 子表页签，不会在主列表查询时自动预加载全部子行）。

## 3. 实体组织隔离基类选择

在 `ACL.SharedEntities` 里定义实体时，按数据的多组织归属模型选基类（角色与组织范围的完整解析规则见设计决定 `0002`）：

| 实体基类 | 实现接口 | 包含的组织列 | 适用场景与运行期行为 |
|---|---|---|---|
| `BaseEntity` | — | 无 | 平台全局字典表，或完全跟随父表归属的从属明细表（如图书复本 `BookCopy`，其数据范围由父表 `Book` 决定） |
| `OrgEntity` | `IHasOrg` | `OrgId`、`EnterpriseId` | **严格按组织隔离**的业务主数据与单据。查询时自动按当前会话组织及授权范围过滤；新增时自动填入当前会话组织。子类 `override` `OrgId` 并叠加 `[NotDuplicate]` 时，自动构成「同组织内唯一」联合索引 |
| `SharedOrgEntity` | `IHasSharedOrg` | `OrgId`、`EnterpriseId` | **全局 + 本组织共享**模型（如页面业务配置、动态内容项）。当 `OrgId` 为 `*`（`IHasOrg.Global`）时对所有组织生效；为具体组织编码时仅对该组织生效 |
