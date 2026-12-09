# 0004：库差异只由框架的数据内核处理

## 状态

已采纳（2026-10-31）

## 背景

五种关系库（SQLite、SQL Server、MySQL、PostgreSQL、Oracle）都要正式支持。2026-10-30 逐库跑全量测试：SQL Server 75、MySQL 43、PostgreSQL 201、Oracle 数十条失败。逐条看，根因不是几个 bug，而是两件事叠加：

1. **怎么跟库打交道没有边界。** 框架和模块里有 74 处原生 SQL（20 个文件，含 QMS 等业务模块）、65 处按 `DbType` 分支（14 个文件）、约 28 处「先试 DDL，失败就吞掉」；41 个测试文件各自 `new ConnectionConfig`，用的不是生产的映射。每处都按 SQLite 的宽松写法写：`IsDeleted = 0`（PostgreSQL 布尔不能和整数比）、`ADD COLUMN … INTEGER`（SQL Server 不认）、不加引号的混合大小写列名（Oracle 对不上）。
2. **日常只有 SQLite 的反馈。** SQLite 什么都接受，过了就算完成；别的库的问题攒到全量扫描才暴露，只能在报错处就地修，补丁越积越多。

## 决定

框架拥有一个**数据内核**（`ACLPlugins.Data.Dialects`），各库差异只在这里出现：

- **方言** `ISqlDialect`，每种库一份：表名、列名、索引名写出的大小写（配置 `Database:IdentifierCase`，`Upper`、`U` 或 `Lower`、`L`，没写时用大写，五种库写同一套）、标识符引号、布尔等字面量、DDL 语句。实体映射与手写 SQL 用同一套拼写。连接上关掉 SqlSugar 的自动折写，否则它会把写好的名字再折回去。目录里这个名字算不算已有的表，用库自己的比较，不在查询上再加一套排序规则。
- **结构变更** 由内核按实体元数据生成：缺列补列取实体上的类型与可空性，和 CodeFirst 建出来的列一致；不可空列必须有默认值，各库都会回填旧行。不再「试一下 `ALTER`、吞掉异常」。
- **连接组装只有一个入口**：生产与测试用同一个方法建 `ConnectionConfig`（映射、审计、Id 注入都在里面），测试不另写映射。
- SqlSugar 负责执行和表达式翻译；能用 SqlSugar 表达式写的查询不写原生 SQL。确实要原生 SQL 的地方，表名、列名、字面量都从方言取。

边界用测试守，不靠人记：方言目录以外按 `DbType` 分支、手写软删字面量、手写 `ADD COLUMN`、测试自建 `ConnectionConfig`，都由架构测试拦下。存量违规列在基线里，**基线只减不增**，修掉一处就必须从基线删掉。

分步推进，每步都让基线变短：

1. 内核骨架（方言、结构变更、连接入口）＋架构测试；迁移 RefPropertyDataLoader、通知补列、Rbac 名称查询、发号器引号。
2. 其余原生 SQL 与 `DbType` 分支收进内核；RefPropertyDataLoader 的子查询条件改由内核生成；`SqlSugarEntityMapping` 的类型映射并入方言。
3. 启动时补结构改为有版本号的迁移步骤（例如 Factory 的旧列搬迁）。
4. 每个 PR 在五个库上跑数据层规格测试；全量每晚跑。

## 考虑过但没选

- **只收口到 SqlSugar、不建内核**：改动最小，但 SqlSugar 自身在各库上的不一致（类型推断、补列）仍会漏出来，边界只能靠约定。
- **换 EF Core**：多库最成熟，但 ManagedEntity、Source Generator、DataOperations 管道都建在 SqlSugar 上，等于重写数据层。

## 后果

- [0003](0003-path-projection-left-join.md) 中路径投影子查询的软删与组织条件不再手写字面量，改由方言生成；第 2 步改由内核统一生成（「不套目标表行范围」不变）。
- 新代码里出现 `DbType.Xxx` 分支或手写方言 SQL，架构测试会失败，要么移进内核，要么用内核已有的能力。
- 启动建表走 `IDbContext.InitTables`（插件侧是 `InitTablesIfEnabled`）。物理名由 `Database:IdentifierCase` 定成一个，映射时生成一次。单个词不组词；它若在五种库保留字并集 `KnownName` 里，末尾再加一个 `_`，五种库加同一个。多个词照常组词，不再按保留字改。结构初始化只认这个名字：没有的表新建，已有的表按同一份列元数据补缺列，并补上 `[NotDuplicate]` 声明的唯一索引（同组多列是一条联合唯一索引）；其它索引不补，不改列的类型。认已有表、已有列只认当前物理名，一张表的列名取一次。开发阶段不改旧名，不记迁移版本。
