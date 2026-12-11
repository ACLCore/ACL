using System.Collections;
using System.Reflection;
using System.Text.Json;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Operations.Pipeline;
using ACLPlugins.Data.Operations.Services;
using ACLPlugins.Data.Operations.Utils;
using ACLPlugins.Data.Services;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Data.Operations;

/// <summary>保存的一条聚合根：主表行、动作、提交的子列表，以及子列表按全量还是增量同步。</summary>
/// <param name="ChildSync">提交的子表是全量（没提交的子行删除）还是增量（只增改）。</param>
internal sealed record SaveRecord<T>(T Entity, DataAction Action, List<ChildListData> Children, ChildSync ChildSync = ChildSync.Replace)
    where T : ManagedEntity;

/// <summary>
/// 保存只有一条路：<see cref="CommitAsync{T}"/> 开事务提交一批聚合根，<see cref="ApplyAsync{T}(SaveRecord{T}, string?)"/> 写一条聚合根，
/// <see cref="WriteRowAsync{T}"/> 写一行。主表行、子表行、导入行、服务端聚合保存都走 <see cref="WriteRowAsync{T}"/>。
/// </summary>
internal sealed class DataSaveExecutor(OperationContext ctx)
{
    private readonly ChildListReconciler _reconciler = new();

    private IServiceProvider Services => ctx.Services;

    // ==========================================
    // 入口：页面单条、页面批量、服务端聚合
    // ==========================================

    public async Task<object> SaveAsync<T>(JsonElement payload, DataAction? forcedAction, string? viewCode) where T : ManagedEntity, new()
    {
        var record = ReadSaveRecord<T>(payload, forcedAction);
        await CommitAsync(new[] { record }, viewCode);
        ClosedGraph.SealUnloadedNavigations(record.Entity);
        return record.Entity;
    }

    /// <summary>服务端聚合保存：子表只增改、不删（服务端手里的聚合常常只放了新行）。</summary>
    public async Task<T> SaveAsync<T>(T aggregate, string? viewCode) where T : ManagedEntity, new()
    {
        var record = CreateSaveRecord(aggregate, null, _reconciler.ExtractLoadedChildren(aggregate)) with { ChildSync = ChildSync.Upsert };
        await CommitAsync(new[] { record }, viewCode);
        return aggregate;
    }

    private sealed class SaveChangesPayload
    {
        public List<JsonElement> Inserts { get; set; } = new();
        public List<JsonElement> Updates { get; set; } = new();
        public List<JsonElement> Deletes { get; set; } = new();
    }

    public Task SaveBatchAsync<T>(JsonElement payload, string? viewCode) where T : ManagedEntity, new()
        => CommitAsync(ReadBatch<T>(payload), viewCode);

    /// <summary>批量保存每一行实际执行的动作（去重），按与执行相同的解析得出，供鉴权。</summary>
    public IReadOnlyList<DataAction> BatchActions<T>(JsonElement payload) where T : ManagedEntity, new()
        => ReadBatch<T>(payload).Select(r => r.Action).Distinct().ToList();

    private List<SaveRecord<T>> ReadBatch<T>(JsonElement payload) where T : ManagedEntity, new()
    {
        var changes = JsonSerializer.Deserialize<SaveChangesPayload>(payload.GetRawText(), DataOperations.JsonOptions)
            ?? throw new InvalidRequestException("保存数据不能为空。");
        var records = new List<SaveRecord<T>>();
        foreach (var row in changes.Inserts ?? new()) records.Add(ReadSaveRecord<T>(row, DataAction.Insert));
        foreach (var row in changes.Updates ?? new()) records.Add(ReadSaveRecord<T>(row, DataAction.Update));
        foreach (var row in changes.Deletes ?? new()) records.Add(ReadSaveRecord<T>(row, DataAction.Delete));
        return records;
    }

    public async Task SaveBatchAsync<T>(BatchSaveDto<T> dto, string? viewCode) where T : ManagedEntity, new()
    {
        var records = new List<SaveRecord<T>>();
        foreach (var row in dto.Inserts ?? new()) records.Add(CreateSaveRecord(row, DataAction.Insert, _reconciler.ExtractLoadedChildren(row)));
        foreach (var row in dto.Updates ?? new()) records.Add(CreateSaveRecord(row, DataAction.Update, _reconciler.ExtractLoadedChildren(row)));
        foreach (var row in dto.Deletes ?? new()) records.Add(CreateSaveRecord(row, DataAction.Delete, new()));
        await CommitAsync(records, viewCode);
    }

    /// <summary>导入写一行：主表加已加载的子列表（全量），不开事务，由导入按块开。</summary>
    public Task ApplyAsync<T>(T entity, string? viewCode) where T : ManagedEntity, new()
        => ApplyAsync(CreateSaveRecord(entity, null, _reconciler.ExtractLoadedChildren(entity)), viewCode);

    /// <summary>写这条聚合根要进事务的实体类型（主表加已加载子列表的类型）。</summary>
    public IEnumerable<Type> TransactionTypes<T>(T entity) where T : ManagedEntity
        => _reconciler.TransactionTypes(_reconciler.ExtractLoadedChildren(entity)).Prepend(typeof(T));

    private SaveRecord<T> ReadSaveRecord<T>(JsonElement payload, DataAction? forcedAction) where T : ManagedEntity, new()
    {
        using var validation = ManagedEntity.SuspendValidation();
        var jsonOptions = DataOperations.JsonOptionsFor(typeof(T));
        var entity = JsonSerializer.Deserialize<T>(payload.GetRawText(), jsonOptions)
            ?? throw new InvalidRequestException("保存数据不能为空。");
        return CreateSaveRecord(entity, forcedAction, _reconciler.ExtractChildren(entity, payload, jsonOptions));
    }

    private static SaveRecord<T> CreateSaveRecord<T>(T entity, DataAction? requestedAction, List<ChildListData> children) where T : ManagedEntity
        => new(entity, ResolveAction(entity, requestedAction), children);

    /// <summary>
    /// 一行实际执行的动作：没指定按主键判断，指定“修改”但主键为空按新增。
    /// 端点、命令鉴权，执行，子表对账都按它。
    /// </summary>
    internal static DataAction ResolveAction(object entity, DataAction? requested)
    {
        var emptyKey = EntityIdHelper.IsDefaultIdValue(EntityIdHelper.GetIdValue(entity));
        var action = requested ?? (emptyKey ? DataAction.Insert : DataAction.Update);
        return action == DataAction.Update && emptyKey ? DataAction.Insert : action;
    }

    // ==========================================
    // 一次提交 → 一条聚合根 → 一行
    // ==========================================

    /// <summary>一个事务提交一批聚合根；外层已有工作单元时加入外层事务。</summary>
    private async Task CommitAsync<T>(IReadOnlyList<SaveRecord<T>> records, string? viewCode) where T : ManagedEntity, new()
    {
        if (records.Count == 0) return;
        using var lazyScope = EntityRuntime.UseLazyLoader(ctx.LazyLoader);
        using var batch = SaveBatch.Begin();
        var types = new HashSet<Type> { typeof(T) };
        foreach (var record in records)
            foreach (var type in _reconciler.TransactionTypes(record.Children)) types.Add(type);
        try
        {
            await Services.GetRequiredService<IUnitOfWorkManager>().ExecuteTransactionAsync(async () =>
            {
                using var touches = ETagTouchScope.Begin();
                foreach (var record in records)
                {
                    if (record.Entity is IHasETag etagged
                        && ETagTouchScope.TryTake(typeof(T), EntityIdHelper.GetIdValue(record.Entity), out var touched))
                        etagged.ETag = touched;
                    await ApplyAsync(record, viewCode);
                }
            }, types.ToArray());
            await batch.FlushCommittedAsync();
        }
        catch (Exception ex)
        {
            ctx.Pages.ThrowFriendlyIfUniqueViolation(ex);
            throw;
        }
    }

    /// <summary>写一条聚合根：主表行 → 子表 → 聚合钩子（只在根上、整张子表写完后触发）。</summary>
    private async Task ApplyAsync<T>(SaveRecord<T> record, string? viewCode) where T : ManagedEntity, new()
    {
        var entity = record.Entity;
        var action = await WriteRowAsync(entity, record.Action, null, viewCode);
        if (action != DataAction.Delete)
            await WriteChildrenAsync(entity, action is DataAction.Insert or DataAction.Copy, record.Children,
                record.Action == DataAction.Copy, record.ChildSync);
        await BusinessRules.OnAggregateSavedAsync(entity, action, Services);
    }

    /// <summary>
    /// 写一行：确定原行 → 范围 → 填充 → 校验 → 管道（范围卡口 → 实体规则 → 插件中间件 → 仓储）。
    /// 不开事务、不写子表；返回实际执行的动作。
    /// </summary>
    /// <param name="knownOriginal">调用方已读出的原行（子表对账按父记录读出的子行），有就不再按主键查。</param>
    private async Task<DataAction> WriteRowAsync<T>(T entity, DataAction action, T? knownOriginal, string? viewCode) where T : ManagedEntity, new()
    {
        var setting = ctx.Pages.Resolve<T>(Services, viewCode);
        var repo = Services.GetRequiredService<IRepository<T>>();
        var id = EntityIdHelper.GetIdValue(entity);
        var insert = action is DataAction.Insert or DataAction.Copy;
        var original = knownOriginal;
        if (original == null && !insert && !EntityIdHelper.IsDefaultIdValue(id))
        {
            original = await FindAnyByIdAsync<T>(id!);
            if (original == null && await RowScopeMiddleware<T>.ExistsIgnoringFiltersAsync(Services, id!))
                throw ForbiddenException.OutOfScope();
        }
        if (action == DataAction.Delete)
        {
            if (EntityIdHelper.IsDefaultIdValue(id)) throw new InvalidRequestException("删除需要有效的主键。");
            if (original == null) throw new NotFoundException("记录不存在或已删除。");
            await BuildDeletePipeline(repo)(new SaveContext { Entity = entity, EntityType = typeof(T),
                Action = action, Original = original, ServiceProvider = Services });
            return action;
        }
        if (!insert && original == null)
        {
            if (!SameKeyAsAttribute.IsDeclaredOn(typeof(T)) || !await HostExistsAsync(typeof(T), id!))
                throw new NotFoundException("记录不存在或已删除。");
            action = DataAction.Insert;
            insert = true;
        }
        else if (!insert && EntityDeleteBehavior.UsesSoftDelete(typeof(T)) && original is ISoftDelete deleted && deleted.IsDeleted)
            throw new ConflictException("记录已删除，不能再保存。");
        if (setting != null) await setting.ExecuteOnFillingAsync(entity, action, Services);
        ctx.Pages.ValidateOrThrow(setting, entity);
        await BuildSavePipeline(repo, insert)(new SaveContext { Entity = entity, EntityType = typeof(T),
            Action = action, Original = insert ? null : original, ServiceProvider = Services });
        return action;
    }

    /// <summary>写一个父行下的全部子列表。新建的父行在写子表期间登记为本次新建，子行规则据此放行。</summary>
    private async Task WriteChildrenAsync(ManagedEntity parent, bool parentIsNew, IReadOnlyList<ChildListData> children, bool copy, ChildSync sync)
    {
        var parentId = EntityIdHelper.GetIdValue(parent);
        if (parentId == null || children.Count == 0) return;
        if (parentIsNew) SaveScope.MarkNew(Services, parentId);
        try
        {
            foreach (var child in children)
                await EntityDispatch.For(child.ChildType).WriteChildListAsync(this, parentId, child.Items, copy, sync);
        }
        finally { if (parentIsNew) SaveScope.ClearNew(Services, parentId); }
    }

    /// <summary>对账器给出每个子行的动作，逐行走 <see cref="WriteRowAsync{T}"/>，再递归写它的子表。子行不触发聚合钩子。</summary>
    public async Task WriteChildListAsync<TChild>(object parentId, IList items, bool copy, ChildSync sync) where TChild : ManagedEntity, new()
    {
        foreach (var plan in await _reconciler.PlanAsync<TChild>(parentId, items, copy, sync, Services))
        {
            var action = plan.Write ? await WriteRowAsync(plan.Row, plan.Action, plan.Original, null) : plan.Action;
            if (action != DataAction.Delete)
                await WriteChildrenAsync(plan.Row, action == DataAction.Insert, plan.Children, copy, sync);
        }
    }

    /// <summary>同主键 1:1 表首次保存前，宿主记录必须存在且当前用户看得见。</summary>
    private Task<bool> HostExistsAsync(Type entityType, object id)
    {
        var hostName = entityType.GetCustomAttribute<SameKeyAsAttribute>(inherit: true)!.HostEntity;
        var hostType = EntityRegistry.GetEntityType(hostName)
            ?? throw new InvalidOperationException($"[SameKeyAs] host entity {hostName} on {entityType.Name} is not registered.");
        return EntityDispatch.For(hostType).IsVisibleAsync(ctx, id);
    }

    // ==========================================
    // 管道：中间件（范围卡口 → 实体规则 → 插件登记）+ 仓储
    // ==========================================

    private SaveDelegate BuildSavePipeline<T>(IRepository<T> repo, bool persistAsInsert) where T : ManagedEntity, new()
    {
        SaveDelegate terminal = async context =>
        {
            var entity = (T)context.Entity;
            if (persistAsInsert)
            {
                var keepAssignedId = context.Action != DataAction.Copy
                    && !EntityIdHelper.IsDefaultIdValue(EntityIdHelper.GetIdValue(entity));
                if (!keepAssignedId)
                    EntityIdHelper.ResetId(entity);
                await repo.InsertAsync(entity);
            }
            else
            {
                await repo.UpdateAsync(entity);
            }
        };

        return SavePipeline.Build(RowScopeMiddleware<T>.WithRegistered(Services), terminal);
    }

    private SaveDelegate BuildDeletePipeline<T>(IRepository<T> repo) where T : ManagedEntity, new()
    {
        SaveDelegate terminal = context => repo.DeleteAsync((T)context.Entity);
        return SavePipeline.Build(RowScopeMiddleware<T>.WithRegistered(Services), terminal);
    }

    /// <summary>按主键查找，含已软删行。一对一业务表首次保存、以及拦截“改已删行”都要用。</summary>
    private async Task<T?> FindAnyByIdAsync<T>(object id) where T : class, new()
    {
        var db = ctx.Db(typeof(T));
        using var lazyScope = EntityRuntime.UseLazyLoader(ctx.LazyLoader);
        using (ManagedEntity.SuspendTracking())
        {
            return await db.Queryable<T>()
                .ClearFilter<ISoftDelete>()
                .Where($"{Dialects.SqlDialectFactory.PrimaryKey(db, typeof(T))} = @id", new { id })
                .FirstAsync();
        }
    }
}
