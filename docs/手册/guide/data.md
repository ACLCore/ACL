---
title: 数据访问
description: DataOperations、IRepository、IUnitOfWorkManager 与 FilterParser。
outline: [2, 3]
---

# 数据访问

持久化层由三块拼起来：数据操作（`DataOperations`）、泛型仓储（`IRepository<TEntity>`）、工作单元管理器（`IUnitOfWorkManager`）。

底层 ORM 是 SqlSugar。连接路由、审计赋值、雪花主键、软删除过滤、组织隔离，都由 `SqlSugarClientFactory` 与 `ISqlDialect` 包住。业务插件代码严禁直接注入 `ISqlSugarClient` 做写操作。

## 1. 写入入口选型

| 场景 | 唯一入口 | 自动执行的横切逻辑 |
|---|---|---|
| **标准实体页（列表行内/弹窗主从保存、导入）** | `DataOperations`（`/api/data/{entity}/save` 或 `execute`） | RBAC 分动作鉴权 + 组织范围核对 + 单号补齐（`OnFillingAsync`）+ 属性特性校验 + `[NotDuplicate]` 排重 + `[BusinessRules].OnSavingAsync` + 脏字段局部更新 + `OnAggregateSavedAsync` + `IEntitySavedObserver` |
| **命令或服务中保存主从聚合根（含 1:N 子表）** | `DataOperations.SaveAsync(entity)` | 与页面保存是同一条路：组织范围、`OnFillingAsync`、属性特性、`[NotDuplicate]`、`[BusinessRules]`、插件保存中间件；自动绑父子外键、保存后调用 `IEntitySavedObserver`。子表只增改不删（内存里没有的子行保留），`OnAggregateSavedAsync` 只在根上触发 |
| **命令或服务中单表增删改** | `IRepository<TEntity>` | 自动生成雪花 `Id`、填创建/修改审计字段、按 `[Database]` 路由副库、处理 `ISoftDelete` 软删 |
| **跨多张独立表的原子操作** | `IUnitOfWorkManager.BeginScopeAsync()` | 开数据库事务作用域，包住多个 `IRepository<T>` 或 `DataOperations.SaveAsync` 调用，显式 `CommitAsync()` 提交 |

## 2. `IRepository<TEntity>` 接口契约

```csharp
public interface IRepository<TEntity> where TEntity : class
{
    // 主键与条件单条查询（读取出的 ManagedEntity 自动调用 MarkOld()，IsNew == false）
    Task<TEntity?> FindAsync(object keyValue, CancellationToken ct = default);
    Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken ct = default);
    Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken ct = default);
    Task<int> GetCountAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken ct = default);

    // 列表与投影查询（自动追加 ISoftDelete.IsDeleted == false 过滤）
    Task<List<TEntity>> GetListAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken ct = default);
    Task<List<TResult>> SelectAsync<TResult>(
        Expression<Func<TEntity, bool>> predicate,
        Expression<Func<TEntity, TResult>> selector,
        CancellationToken ct = default);
    Task<PagedResult<TEntity>> GetPagedListAsync(int skipCount, int maxResultCount, string sorting, CancellationToken ct = default);
    IQueryable<TEntity> GetQueryable();

    // 写操作（单次调用即落库；若外层存在 IUnitOfWorkManager 作用域则自动加入当前事务）
    Task<TEntity> InsertAsync(TEntity entity, CancellationToken ct = default);
    Task InsertManyAsync(IEnumerable<TEntity> entities, CancellationToken ct = default);
    Task<TEntity> UpdateAsync(TEntity entity, CancellationToken ct = default);
    Task UpdateManyAsync(IEnumerable<TEntity> entities, CancellationToken ct = default);

    // 删除：默认软删（设置 IsDeleted = true）；标有 [HardDelete] 或调用 HardDeleteAsync 时物理删除
    Task DeleteAsync(TEntity entity, CancellationToken ct = default);
    Task DeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken ct = default);
    Task HardDeleteAsync(TEntity entity, CancellationToken ct = default);
    Task HardDeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken ct = default);
}
```

### 脏字段局部更新与并发控制

- **局部 `UPDATE`**：从仓储 `FindAsync` / `FirstOrDefaultAsync` 读出的托管实体已标记为 `MarkOld()`。只改 `book.Name = "新书名"` 再调 `UpdateAsync(book)` 时，底层只生成 `UPDATE LIB_BOOK SET Name = @p0, UpdatedAt = @p1 WHERE Id = @id`，不会盖掉其他未改列。
- **乐观并发（`IHasETag`）**：实现 `IHasETag` 的实体更新时会核对并发令牌。版本不匹配就抛 `OptimisticConcurrencyException`（映射为 `CONFLICT`）。

## 3. 跨表事务（`IUnitOfWorkManager`）与聚合保存（`DataOperations.SaveAsync`）

```csharp
public sealed class BookCirculationService
{
    private readonly IUnitOfWorkManager _uow;
    private readonly DataOperations _data;
    private readonly IRepository<BookBorrowLog> _logs;

    public BookCirculationService(
        IUnitOfWorkManager uow,
        DataOperations data,
        IRepository<BookBorrowLog> logs)
    {
        _uow = uow;
        _data = data;
        _logs = logs;
    }

    public async Task RegisterBookWithCopiesAsync(Book book)
    {
        await using var scope = await _uow.BeginScopeAsync();

        // 1. 级联保存 Book 主表及其 Copies 子表，并执行 BookRules.OnSavingAsync
        await _data.SaveAsync(book);

        // 2. 写入关联流水表
        await _logs.InsertAsync(new BookBorrowLog
        {
            BookId = book.Id,
            Action = "InitStock"
        });

        // 3. 显式提交事务（若未调用 CommitAsync 即离开 using 块，事务自动回滚）
        await scope.CommitAsync();
    }
}
```

## 4. 多数据库路由（`[Database]`）

实体落在独立副库（不是 `DefaultConnection`）时，在共享实体类上标 `[Database("SecondaryDb")]`，并在插件或宿主的 `ConnectionConfigs` 里配对应 `ConfigId`。

`IRepository<T>`、`DataOperations` 以及 `[NotDuplicate]` 排重，都会经 `SqlSugarClientFactory` 自动路由到 `"SecondaryDb"` 连接。

## 5. `FilterParser` 动态查询 DSL 规范

前端 `PageQueryBar`、表头筛选器，或外部调 `/api/data/{entity}/list?filter=...` 时，过滤字符串由 `FilterParser` 编译成强类型表达式树：

| 语法形态 | 支持的操作符 | 示例 |
|---|---|---|
| **标准二元 DSL** | `eq`、`neq`、`gt`、`ge`、`lt`、`le`、`like`、`startswith`、`endswith`、`in` | `Code eq 'TP311' and TotalCopies ge 5` |
| **OData 函数语法** | `contains`、`startswith`、`endswith` | `contains(Name, '算法') and IsEnabled eq true` |

- **严格失败策略（Fail-Closed）**：`filter` 里出现未知属性名、非法操作符或语法错误时，`FilterParser` 直接抛 `FilterSyntaxException` 中断查询，不会静默丢掉条件（避免解析失败却把数据范围放开）。
- **自定义过滤参数拦截**：查询栏带了非实体物理列参数（如树节点分类 `treeCategoryId`）时，在 `PageView<T>.OnGlobal()` 里声明 `View.UseFilterParameter("treeCategoryId")`。数据操作在调 `FilterParser` 前先剥掉该参数，交给 `PageView.OnQuerying` 转成真实的 LINQ 子查询条件。
