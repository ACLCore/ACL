---
name: acl-plugin-db-crud
description: ACLPlugins 框架底层数据库 CURD 及工作单元 (UnitOfWork) 操作开发规范指南。当需要做数据库读写操作时参考此规范。
---

# ACLPlugins 数据库操作指南

业务代码只依赖持久化抽象：`IRepository<T>`、`IUnitOfWorkManager`、`IEntityLazyLoader`。当前适配层是 SqlSugar（将来可换 EF Core 等），**不要把厂商 API 写进插件/领域**。

写操作走泛型仓储；跨多表用 `IUnitOfWorkManager` 包事务。当前实现没有变更缓冲区：`Insert`/`Update`/`Delete` **立刻执行 SQL**，`CommitAsync` 只提交事务。

1. **写操作与标准 CRUD**：注入 `IRepository<T>`，不要注入 `IDbContext` / `DbContext` / 具体 ORM 客户端。
2. **复杂报表与动态查询**：可注入当前实现的只读查询客户端，**仅限只读**。业务写入统一走仓储以执行审计、权限与并发控制；事务是否参与取决于是否使用同一作用域的同一连接。

## 1. 单一实体的基本 CRUD

单表、不需要跨表事务时，直接调仓储即可，调用返回时数据已经落盘。

### 依赖注入
```csharp
public class MyService
{
    private readonly IRepository<MyEntity> _repo;

    public MyService(IRepository<MyEntity> repo)
    {
        _repo = repo;
    }
}
```

### 插入 (Insert)
```csharp
await _repo.InsertAsync(new MyEntity { Code = "123", Name = "Test" });

await _repo.InsertManyAsync(new List<MyEntity> { entity1, entity2 });
```

`InsertAsync` 对 int 自增主键会把数据库生成的值写回实体，并且不把它标成待保存的修改。long 主键在插入前写入雪花，不走这条路径。`InsertManyAsync` 不回写 int 自增主键。

### 查询 (Query)
```csharp
var all = await _repo.GetListAsync();
var specific = await _repo.GetListAsync(x => x.Code == "123");
var single = await _repo.FindAsync(id);
```

### 更新与删除
```csharp
entity.Name = "New Name";
await _repo.UpdateAsync(entity);

await _repo.DeleteAsync(entity);
```

`DeleteAsync` 对 `BaseEntity` 默认走**软删除**（写 `IsDeleted` 并复用 `UpdatedAt` / `UpdatedBy`，查询过滤器默认隐藏已删行）；未实现 `ISoftDelete` 的实体仍为物理删除。仅需真删行时在实体类标 `[HardDelete]`（规则与示例见 `acl-plugin-entity-definition`）。

需要去掉物理行时也可用 `HardDeleteAsync`。典型场景：唯一约束的中间表（`SysUserOrgRole`、`SysPermGrant`、登录映射、令牌）、模块目录同步删掉的视图/按钮、**全量替换型目录**（如 `SYS_MENU` 的 ReplaceAll）。中间表建议直接 `[HardDelete]`，业务删除就是硬删。

全量替换时不要用 `DeleteAsync`/`DeleteManyAsync`：软删行仍占唯一键，再插入同 Code 会冲突，还会留下已删行。应 `HardDeleteAsync(_ => true)`（或按谓词物理清空）后再 `InsertAsync`。

`UpdateAsync` 对 `ManagedEntity` 只更新脏列；带 `IHasETag` 的实体会做乐观并发。

## 2. 复杂多表操作与事务

多表写入必须用 `IUnitOfWorkManager`。作用域内的仓储调用立刻发 SQL，只是挂在同一条事务上；`CommitAsync` 提交，离开作用域且未提交则回滚。

### 依赖注入
```csharp
public class OrderService
{
    private readonly IRepository<Order> _orderRepo;
    private readonly IRepository<OrderDetail> _detailRepo;
    private readonly IUnitOfWorkManager _uowManager;

    public OrderService(
        IRepository<Order> orderRepo,
        IRepository<OrderDetail> detailRepo,
        IUnitOfWorkManager uowManager)
    {
        _orderRepo = orderRepo;
        _detailRepo = detailRepo;
        _uowManager = uowManager;
    }
}
```

### 事务执行

```csharp
public async Task<bool> CreateOrderAsync(Order order, List<OrderDetail> details)
{
    await using var tx = await _uowManager.BeginScopeAsync(typeof(Order), typeof(OrderDetail));

    await _orderRepo.InsertAsync(order);

    foreach (var detail in details)
    {
        detail.OrderId = order.Id;
        await _detailRepo.InsertAsync(detail);
    }

    await tx.CommitAsync();
    return true;
}
```

也可以用 `await _uowManager.ExecuteTransactionAsync(async () => { ... }, typeof(Order), typeof(OrderDetail));`，异常时自动回滚。

### 跨库事务

副库实体标 `[Database("IotDb")]`，`ConfigId` 必须出现在 `appsettings.json` 的 `ConnectionConfigs` 里。仓储按实体自动路由到对应库，业务代码不碰连接。

```json
"ConnectionConfigs": [
  { "ConfigId": "DefaultConnection", "DbType": "SqlServer", "ConnectionString": "..." },
  { "ConfigId": "IotDb", "DbType": "PostgreSQL", "ConnectionString": "..." }
]
```

```csharp
[Database("IotDb")]
public partial class IotDevice : OrgEntity { /* ... */ }

public async Task BindDeviceAsync(Order order, IotDevice device)
{
    // 两个库的实体类型都要传，漏传的库不进事务
    await using var tx = await _uowManager.BeginScopeAsync(typeof(Order), typeof(IotDevice));
    await _orderRepo.UpdateAsync(order);
    await _deviceRepo.InsertAsync(device);
    await tx.CommitAsync();
}
```

每个库各开一个本地事务。抛错或未 `CommitAsync` 就离开作用域，所有**尚未提交**的库一起回滚。不是分布式 2PC：库 A 已提交、库 B 提交失败时，A 撤不回，框架会报部分提交。可运行的例子见 `src/Tests/ACLPlugins.Tests/CrossDatabaseUnitOfWorkTests.cs`。

### 2.1 聚合级联保存 (`DataOperations.SaveAsync`)

对已在内存里组装好的主从实体，注入 `DataOperations`，调 `SaveAsync(entity)` 一次保存整棵已载入的子列表。规则和页面保存完全一样（组织范围、`OnFillingAsync`、校验、`[BusinessRules]`、插件中间件）。空主键插入，已有主键更新，主键不存在报「记录不存在」（`[SameKeyAs]` 的 1:1 部件除外，首次保存插入）；`ReferenceType.Parent` 外键自动回填。子表只增改不删：内存里没有的子行保留，要删子行就显式调 `IRepository<TChild>.DeleteAsync`。未访问过的懒列表不会被查询出来再写一遍。

```csharp
var module = new SysModule { ModuleCode = "WMS", DisplayName = "仓储管理" };
var view = new SysPageView { ViewCode = "Inbound", DisplayName = "入库单" };
view.Buttons.Add(new SysViewCommand { ButtonCode = "CMD.Add", DisplayName = "新增" });
module.PageViews.Add(view);

await data.SaveAsync(module);
```

不要再对 `ISqlSugarClient` 做级联写入。

`ISoftDelete` 实体的业务键（`[NotDuplicate]`）在软删后仍然占用。排重校验和 Identity 建用户都会看见已删行；登录会话仍走默认过滤器，已删账号不能登录。要腾出编码，只能 `HardDeleteAsync`。

### 2.2 工作单元内异常

1. **重新抛出**：`catch` 里记录后 `throw new BusinessException(...)`。未调 `CommitAsync` 时离开作用域会回滚。
2. **嵌套失败**：内层未提交会将共享事务标为只能回滚，即使外层捕获异常，最终提交也会失败。当前不提供保存点隔离。嵌套是「加入外层事务」而不是再开一条独立连接上的子事务。
3. **主动放弃**：校验失败直接抛异常或离开作用域不调用 `CommitAsync`，事务会回滚。

## 3. 复杂查询、IN 列表上限与报表

复杂只读查询可注入 `ISqlSugarClient`（仅限只读）。业务写入仍必须走 `IRepository<T>`，以便审计、权限与并发控制生效。

同一 DI 作用域内的直接客户端写入会参与当前事务，但会绕过仓储管线。新建的 DI 作用域不会加入原事务。

### 3.1 避免手写 `IN` 与 `SqlInList` 规范

`SqlInList` / `SqlParameters` 在 `ACLPlugins.Data`（命名空间仍 `ACLPlugins.Core.Framework`）。插件已引用 Data 即可用。

1. **优先从源头避免 `IN`**：
   - 列表展示 N:1 关联字段：在实体声明 `[Ref(nameof(Nav), nameof(Nav.Field))]`（`RegisterRefProperty`），禁止在 `OnFetchedAsync` 里拿 `ids.Contains` 再查一遍。
   - 跨表存在性过滤（如「已判退但未建不合格单」）：用 `SqlFunc.Subqueryable<T>().Where(...).NotAny()` / `.Any()`，禁止先拉全表 Id 到内存再 `Contains`。
   - 树节点路径过滤：直接 `query.Where(o => o.Id == id || o.IdPath.StartsWith(path))`，禁止先查出子孙 Id 列表再 `Contains`。
2. **编译期禁用 `.In(list)`（`RS0030`）**：
   - SqlSugar 的 `Queryable.In(list)` 和 `Deleteable.In(list)` 在 Oracle 下超过 1000 项不会自动拆分，已在 `BannedSymbols.txt` + `.editorconfig` 中设为编译错误。
3. **确需按离散值集合查询或删除时的唯一写法**：
   - **LINQ 表达式查询 / 删除**：写 `list.Contains(x.Id)`，或运行时属性用 `SqlInList.ContainsExpression<T>(property, values)`（SqlSugar 在 Oracle 下自动按 1000 项分组）。
   - **原生 SQL（`db.Ado`）无上限集合**：用 `foreach (var batch in SqlInList.Split(db, values, "v"))` 按 `SqlInList.MaxItems`（900）分批执行，传入 `batch.Parameters.ToArray()`。
   - **原生 SQL 单条语句内展开**：用 `SqlInList.Render(db, column, values, "v")`（超出 `SqlInList.MaxParameters` 2000 会抛 `ArgumentOutOfRangeException`）。
   - **手写参数创建**：统一用 `SqlParameters.Create(name, value)`（固定标注 `DbType` 并将短字符串 `Size` 设为 4000，防止污染 SQL Server 执行计划缓存）。

## 4. 注意事项

1. 不要在 Service 层注入 `IDbContext`；业务代码依赖 `IRepository<T>` / `IUnitOfWorkManager` / `IEntityLazyLoader`，便于以后换 EF Core 等实现。
2. 没有 `autoSave`，也没有「先缓冲、Commit 时再写库」。事务里的每次 `InsertAsync`/`UpdateAsync` 都已经执行。
3. 作用域抛异常会自动回滚，不要写大量手动 Rollback。

### 4.1 一次操作的数据作用域

- 一次 HTTP 请求是一个插件作用域。插件路由、命令处理器、仓储共用这个作用域里的数据库客户端，同一事务里互相能读到未提交的写入。宿主自己的服务（身份校验等）用的是另一个客户端，不在这个事务里，只做只读。
- Blazor 电路里，一个作用域对应一次操作：一条命令，或组件对注入的插件服务接口（`ForwardShellScoped`）的一次异步调用。它和电路同一代插件、同一身份，调用期间是环境容器，调用结束即释放。同一页面的组件会同时运行（侧栏切页时和新页面一起查库），这样每次调用各用各的连接。
- Blazor 页面经注入的业务服务接口或命令读写数据。直接 `@inject` 的仓储或 `ISqlSugarClient` 落在电路作用域上，与同页其它组件共用一个连接，MySQL 下并发查询报「连接正在使用」。
- 经服务异步调用拿到的实体，调用结束后它的作用域已释放：需要的关联数据在服务方法里读完再返回。
- 进程内事件的处理器在新作用域里执行，看不到发布方未提交的数据，发布方回滚也撤不回处理器的写入。事件在 `CommitAsync` 之后发布。
- 加行锁（`WithUpdateLock`）的读取必须在事务里。SQLite 以外的库，事务外的行锁在查询结束就释放。
- 同一作用域里的数据库调用按顺序执行，不要 `Task.WhenAll` 并行。

### 4.2 懒加载

- 仓储返回的托管实体绑定原作用域的懒加载器（`ResolvedLazyLoader`），以便看见同一连接上的未提交数据，并按关联实体的 Database 配置路由。实体应在 scope 释放前完成关联读取；释放后不要再触发懒加载。
- `BeginScopeAsync` 内新建实体使用当前操作的懒加载器。直接查询如需关联读取，可使用 `EntityRuntime.UseLazyLoader(sp.GetRequiredService<IEntityLazyLoader>())` 显式包裹。
- 外层事务需声明本次操作涉及的全部实体库。跨库目前是按连接顺序提交的本地事务，不保证分布式原子性；具体引擎如何开多库事务属于 `ACLPlugins.Data` 实现细节。

ORM 厂商用法（连接生命周期、嵌套 API、连接池等）只写在对应实现里（当前为 SqlSugar 适配层），不要写进业务插件。
