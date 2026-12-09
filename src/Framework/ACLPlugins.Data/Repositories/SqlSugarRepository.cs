using ACLPlugins.Core.Framework;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 基于 SqlSugar 的通用泛型仓储实现。
    /// 查询装配期间自动开启 <see cref="ManagedEntity.SuspendTracking"/>，避免 ORM 映射污染脏状态；
    /// 更新时利用 <see cref="ManagedEntity.GetDirtyProperties"/> 生成精准脏字段 UPDATE，
    /// 并对实现 <see cref="IHasETag"/> 的实体自动执行乐观并发控制。
    /// </summary>
    /// <typeparam name="TEntity">实体类型</typeparam>
    public class SqlSugarRepository<TEntity> : IRepository<TEntity>, IReadScopeSource where TEntity : class, new()
    {
        protected readonly ISqlSugarClient _db;
        private readonly ICurrentUserService? _currentUser;
        private readonly IServiceProvider? _serviceProvider;
        private readonly IEntityLazyLoader _lazyLoader;

        public SqlSugarRepository(ISqlSugarClient db, ICurrentUserService? currentUser = null, IServiceProvider? serviceProvider = null)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));
            _lazyLoader = serviceProvider?.GetService<IEntityLazyLoader>() ?? new SqlSugarLazyLoader(db, serviceProvider);
            _currentUser = currentUser;
            _serviceProvider = serviceProvider;
            _db = SqlSugarDbRouter.Resolve(db, typeof(TEntity));
        }

        private async Task<ISugarQueryable<TEntity>> ReadQueryAsync()
        {
            var query = _db.Queryable<TEntity>();
            if (!typeof(IHasOrgNode).IsAssignableFrom(typeof(TEntity)) || DataAuthContext.IsLoadAll) return query;
            if (_serviceProvider == null) return query.Where(_ => false);
            return await ACLPlugins.Data.Security.EntityRowFilters.ApplyAsync(query, _serviceProvider);
        }

        private TEntity? Attach(TEntity? entity, bool markOld = false)
        {
            if (entity is ManagedEntity managed)
            {
                managed.AttachLazyLoader(_lazyLoader);
                if (markOld) managed.MarkOld();
            }
            return entity;
        }

        private List<TEntity> Attach(List<TEntity> entities, bool markOld = false)
        {
            foreach (var entity in entities) Attach(entity, markOld);
            return entities;
        }

        public async Task<TEntity?> FindAsync(object[] keyValues, CancellationToken cancellationToken = default)
        {
            if (keyValues == null || keyValues.Length == 0)
                throw new ArgumentException("必须提供至少一个主键值。", nameof(keyValues));

            using (ManagedEntity.SuspendTracking())
            {
                var entityInfo = _db.EntityMaintenance.GetEntityInfo<TEntity>();
                var pkColumns = entityInfo.Columns.Where(c => c.IsPrimarykey).ToList();
                if (pkColumns.Count == 0)
                    throw new InvalidOperationException($"实体 {typeof(TEntity).Name} 未定义主键，无法使用 FindAsync。");
                if (pkColumns.Count != keyValues.Length)
                    throw new ArgumentException($"实体 {typeof(TEntity).Name} 有 {pkColumns.Count} 个主键，但提供了 {keyValues.Length} 个键值。");

                var whereParts = new List<string>();
                var parameters = new Dictionary<string, object>();
                for (int i = 0; i < pkColumns.Count; i++)
                {
                    var paramName = "pk" + i;
                    whereParts.Add($"{Dialects.SqlDialectFactory.Column(_db, typeof(TEntity), pkColumns[i].PropertyName)} = @{paramName}");
                    parameters.Add(paramName, keyValues[i]);
                }

                return Attach(await (await ReadQueryAsync())
                                 .Where(string.Join(" AND ", whereParts), parameters)
                                 .FirstAsync(), markOld: true);
            }
        }

        public Task<TEntity?> FindAsync(object keyValue, CancellationToken cancellationToken = default)
            => FindAsync(new[] { keyValue }, cancellationToken);

        public async Task<List<TEntity>> GetListAsync(CancellationToken cancellationToken = default)
        {
            using (ManagedEntity.SuspendTracking())
            {
                return Attach(await (await ReadQueryAsync()).ToListAsync(), markOld: true);
            }
        }

        public async Task<List<TEntity>> GetListAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        {
            using (ManagedEntity.SuspendTracking())
            {
                return Attach(await (await ReadQueryAsync()).Where(predicate).ToListAsync(), markOld: true);
            }
        }

        public async Task<PagedResult<TEntity>> GetPagedListAsync(int skipCount, int maxResultCount, string sorting, CancellationToken cancellationToken = default)
        {
            using (ManagedEntity.SuspendTracking())
            {
                var query = await ReadQueryAsync();
                if (!string.IsNullOrWhiteSpace(sorting))
                {
                    query = query.OrderBy(sorting);
                }

                var totalCount = await query.CountAsync();
                var items = await query.Skip(skipCount).Take(maxResultCount).ToListAsync();
                return new PagedResult<TEntity>(totalCount, Attach(items, markOld: true));
            }
        }

        public virtual async Task<TEntity> InsertAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            using var operationScope = ACLPlugins.Data.Security.OrganizationDataOperation.Enter(typeof(TEntity), "Add");
            Attach(entity);
            EnsureClientGeneratedId(entity);
            StampCreatedAudit(entity);
            await EnsureNewRowInScopeAsync(entity);
            await InsertRowAsync(entity);
            return Attach(entity)!;
        }

        /// <summary>
        /// 后台任务写入。信任实体自带的组织，不用当前会话组织覆盖。
        /// 不在 <see cref="IRepository{TEntity}"/> 上，请求路径和 DataOperations 看不到。
        /// </summary>
        public virtual async Task<TEntity> InsertWithEntityOrgAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            if (entity is not OrgEntity org || string.IsNullOrWhiteSpace(org.OrgId) || string.IsNullOrWhiteSpace(org.EnterpriseId))
                throw new InvalidOperationException("后台写入必须带上组织和企业（全局行写 *）。");

            EnsureClientGeneratedId(entity);
            StampCreatedAudit(entity, keepEntityOrg: true);
            await _db.Insertable(entity).ExecuteCommandAsync(cancellationToken);
            return Attach(entity)!;
        }

        public virtual async Task InsertManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
        {
            using var operationScope = ACLPlugins.Data.Security.OrganizationDataOperation.Enter(typeof(TEntity), "Add");
            var list = entities?.ToList();
            if (list == null || list.Count == 0) return;

            foreach (var entity in list)
            {
                EnsureClientGeneratedId(entity);
                StampCreatedAudit(entity);
                await EnsureNewRowInScopeAsync(entity);
            }
            await _db.Insertable(list).ExecuteCommandAsync();
            Attach(list);
        }

        public virtual async Task<TEntity> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            using var operationScope = ACLPlugins.Data.Security.OrganizationDataOperation.Enter(typeof(TEntity), ACLPlugins.Data.Security.OrganizationDataOperation.ActionFor(typeof(TEntity)) == "Delete" ? "Delete" : "Save");
            Attach(entity);
            if (entity is ManagedEntity managed)
            {
                // 精准脏更新：只更新被修改过的列；过滤掉 [NotMapped] 的导航/子列表属性
                var dirtyFields = managed.GetDirtyProperties()
                                         .Select(p => p.Name)
                                         .Where(IsMappedColumn)
                                         .ToList();
                if (entity is IHasOrg or IHasSharedOrg)
                {
                    dirtyFields.Remove(nameof(IHasOrg.OrgId));
                    dirtyFields.Remove(nameof(IHasOrg.EnterpriseId));
                }

                if (dirtyFields.Count == 0) return Attach(entity)!;

                await EnsureRowInScopeAsync(entity);
                await EnsureNewRowInScopeAsync(entity);
                StampUpdatedAudit(managed);
                foreach (var name in managed.GetDirtyProperties().Select(p => p.Name).Where(IsMappedColumn))
                {
                    if (!dirtyFields.Contains(name))
                        dirtyFields.Add(name);
                }

                if (entity is IHasOrg or IHasSharedOrg)
                {
                    dirtyFields.Remove(nameof(IHasOrg.OrgId));
                    dirtyFields.Remove(nameof(IHasOrg.EnterpriseId));
                }

                if (entity is IHasETag etagEntity)
                {
                    // 乐观并发控制：带上旧 ETag 作为更新条件，版本不匹配则整单失败
                    string oldETag = etagEntity.ETag ?? "1";
                    int currentVer = int.TryParse(oldETag, out int parsed) ? parsed : 1;
                    string newETag = (currentVer + 1).ToString();

                    etagEntity.ETag = newETag;
                    if (!dirtyFields.Contains(nameof(IHasETag.ETag)))
                    {
                        dirtyFields.Add(nameof(IHasETag.ETag));
                    }

                    // 列名走 SqlSugar 方言翻译（Oracle/PG 带引号、大小写与建表一致）。
                    // 以前用 nameof(ETag) 裸写，Oracle 上变成 "ETAG"，对不上建出来的 "ETag"。
                    var entityInfo = _db.EntityMaintenance.GetEntityInfo<TEntity>();
                    var builder = _db.Queryable<TEntity>().QueryBuilder.Builder;
                    string Col(EntityColumnInfo? c, string fallback)
                    {
                        var name = string.IsNullOrEmpty(c?.DbColumnName) ? (c?.PropertyName ?? fallback) : c.DbColumnName;
                        return builder.GetTranslationColumnName(name);
                    }
                    var pkColumn = entityInfo.Columns.FirstOrDefault(c => c.IsPrimarykey);
                    var pkDbName = Col(pkColumn, "Id");
                    var etagDbName = Col(
                        entityInfo.Columns.FirstOrDefault(c => c.PropertyName == nameof(IHasETag.ETag)),
                        nameof(IHasETag.ETag));
                    var pkVal = pkColumn?.PropertyInfo?.GetValue(entity);

                    int rows = await _db.Updateable(entity)
                                        .UpdateColumns(dirtyFields.ToArray())
                                        .Where($"{pkDbName} = @pkVal AND {etagDbName} = @oldETag", new { pkVal, oldETag })
                                        .ExecuteCommandAsync();

                    if (rows == 0)
                    {
                        throw OptimisticConcurrencyException.StaleData();
                    }

                    // 批保存同事务内规则侧写抬高版本时，供后续 Updates 对齐，避免单用户误报并发
                    ETagTouchScope.Note(typeof(TEntity), pkVal, newETag);
                }
                else
                {
                    await _db.Updateable(entity).UpdateColumns(dirtyFields.ToArray()).ExecuteCommandAsync();
                }
            }
            else
            {
                await EnsureRowInScopeAsync(entity);
                await EnsureNewRowInScopeAsync(entity);
                await _db.Updateable(entity).ExecuteCommandAsync();
            }
            return Attach(entity)!;
        }

        public virtual async Task UpdateManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
        {
            using var operationScope = ACLPlugins.Data.Security.OrganizationDataOperation.Enter(typeof(TEntity), "Save");
            if (entities == null) return;
            var list = entities.ToList();
            // 先整批查范围再写：有一行不在范围内就整批拒绝，不能只改看得见的那部分（树形 IdPath 会一半新一半旧）
            foreach (var entity in list)
                await EnsureRowInScopeAsync(entity);
            await InTransactionAsync(async () =>
            {
                foreach (var entity in list)
                    await UpdateAsync(entity, cancellationToken);
            });
        }

        /// <summary>
        /// 逐行写的批量操作放进同一个事务：中途失败整批回滚。外层已有事务时直接加入，不另开。
        /// </summary>
        protected async Task InTransactionAsync(Func<Task> work)
        {
            var transaction = await SqlSugarTransactionParticipation.BeginAsync(_db, CancellationToken.None);
            try
            {
                await work();
                await transaction.CommitAsync(CancellationToken.None);
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        /// <summary>
        /// 按主键改、删之前，先带过滤器（组织/企业 + 实体登记的行范围）查一次原行。查不到说明不存在
        /// 或不在当前用户的数据范围内，直接拒绝，防止按 Id 改写别人的行（树形保存批量改下级也走这里）。
        /// </summary>
        protected virtual async Task EnsureRowInScopeAsync(TEntity entity)
        {
            if (ACLPlugins.Security.DataAuthContext.IsLoadAll) return;
            if (entity is IHasOrgNode && _serviceProvider == null) throw OrgScope.NotFoundOrOutOfScope();
            await EnsureStoredOrgWritableAsync(entity);
            var rowFilter = await GetRowFilterAsync();
            if (entity is not IHasOrg and not IHasSharedOrg && rowFilter == null) return;
            var entityInfo = _db.EntityMaintenance.GetEntityInfo<TEntity>();
            var pkColumn = entityInfo.Columns.FirstOrDefault(c => c.IsPrimarykey);
            var pkVal = pkColumn?.PropertyInfo?.GetValue(entity);
            if (pkVal == null) return;
            var query = _db.Queryable<TEntity>().ClearFilter<ISoftDelete>().In(pkVal);
            if (rowFilter != null) query = query.Where(rowFilter);
            if (!await query.AnyAsync())
                throw ACLPlugins.Abstractions.Routing.ForbiddenException.OutOfScope();
        }

        /// <summary>
        /// 新增和修改：新值本身也要落在当前操作人的范围内（只用只看行自身字段的条件，
        /// 见 <see cref="ACLPlugins.Data.Security.IEntityRowFilter{T}.CheckNewValues"/>）。
        /// </summary>
        private async Task EnsureNewRowInScopeAsync(TEntity entity)
        {
            if (entity is IHasOrgNode && _serviceProvider == null && !DataAuthContext.IsLoadAll)
                throw OrgScope.NotFoundOrOutOfScope();
            if (_serviceProvider == null || ACLPlugins.Security.DataAuthContext.IsLoadAll) return;
            if (string.IsNullOrEmpty(_currentUser?.UserId))
            {
                // 没有登录用户：受行范围约束的实体一律拒绝，系统代码需要写时显式开 DataAuthContext.LoadAll()
                if (await GetRowFilterAsync() != null)
                    throw new InvalidOperationException("没有登录用户，不能写入受数据范围约束的记录。");
                return;
            }
            EnsureRowFiltersRegistered();
            if (!await ACLPlugins.Data.Security.EntityRowFilters.AllowsNewValueAsync(entity, _serviceProvider))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("要保存的记录不在你的数据范围内。");
        }

        /// <summary>改删共享表的行：按库里存的组织/企业问 OrgScope（客户端带来的值不算）。</summary>
        private async Task EnsureStoredOrgWritableAsync(TEntity entity)
        {
            if (entity is not IHasSharedOrg) return;
            var scope = Scope;
            if (scope.IsSystem) return;
            var pk = _db.EntityMaintenance.GetEntityInfo<TEntity>().Columns.FirstOrDefault(c => c.IsPrimarykey);
            var pkVal = pk?.PropertyInfo?.GetValue(entity);
            if (pkVal == null) return;
            if (await scope.IsStoredRowOutsideAsync<TEntity>(_db, pkVal))
                throw OrgScope.NotFoundOrOutOfScope();
        }

        private static bool IsOrgScoped =>
            typeof(IHasOrg).IsAssignableFrom(typeof(TEntity)) || typeof(IHasSharedOrg).IsAssignableFrom(typeof(TEntity));

        /// <summary>
        /// 当前操作人对这个实体登记的行范围（没有限制时为 null）。
        /// 没有登录用户时默认拒绝：只要这个实体登记了行范围，就返回恒假条件。
        /// 后台任务、初始化、同步这类系统代码需要全量时必须显式开 <c>DataAuthContext.LoadAll()</c>。
        /// </summary>
        private async Task<Expression<Func<TEntity, bool>>?> GetRowFilterAsync()
        {
            if (_serviceProvider == null || ACLPlugins.Security.DataAuthContext.IsLoadAll)
                return null;
            if (!string.IsNullOrEmpty(_currentUser?.UserId))
            {
                EnsureRowFiltersRegistered();
                return await ACLPlugins.Data.Security.EntityRowFilters.GetAsync<TEntity>(_serviceProvider);
            }
            // 普通业务表的系统写入不受影响；实体自己登记的行范围（用户、附件、组织等）一律拒绝。
            // 组织节点过滤器对所有实体都解析得到，只对 IHasOrgNode 实体算作登记。
            if (await ACLPlugins.Data.Security.EntityRowFilters.GetAsync<TEntity>(_serviceProvider) != null)
                return _ => false;
            var registered = _serviceProvider.GetServices<ACLPlugins.Data.Security.IEntityRowFilter<TEntity>>()
                .Any(f => f is not ACLPlugins.Data.Security.OrganizationNodeRowFilter<TEntity> || typeof(IHasOrgNode).IsAssignableFrom(typeof(TEntity)));
            return registered ? _ => false : null;
        }

        /// <summary>
        /// 有登录用户时，当前容器里必须至少登记了一个 <c>IEntityRowFilter&lt;TEntity&gt;</c>（至少有通用的组织节点过滤器）。
        /// 一个都解析不到说明这个容器漏了行范围注册（见 <c>AddRowScopeServices</c>），这时查不了范围，直接拒绝，
        /// 而不是当成“不限制”放行。过滤器解析到了但返回 null（平台管理员、实体没有范围规则）照常放行。
        /// </summary>
        private void EnsureRowFiltersRegistered()
        {
            if (_serviceProvider!.GetServices<ACLPlugins.Data.Security.IEntityRowFilter<TEntity>>().Any())
                return;
            throw new InvalidOperationException(
                $"Row filter not registered in this container: no IEntityRowFilter<{typeof(TEntity).Name}> is registered, "
                + "so the data scope cannot be checked (行范围过滤器未在当前容器注册，无法检查数据范围，已拒绝)。");
        }

        /// <summary>
        /// 按条件物理删除前：条件命中的行里只要有一行不在当前操作人的范围内，就整体拒绝，什么都不删。
        /// </summary>
        private async Task EnsurePredicateInScopeAsync(Expression<Func<TEntity, bool>> predicate)
        {
            if (ACLPlugins.Security.DataAuthContext.IsLoadAll) return;
            var rowFilter = await GetRowFilterAsync();
            if (rowFilter == null && !IsOrgScoped) return;
            // 物理删除不走查询过滤器，所以先不带任何过滤器数一遍真正会删掉多少行。
            var all = await OrgScopeQueries.CountInAnyOrgAsync(_db, predicate);
            if (all == 0) return;
            // 要和逐条删除（EnsureRowInScopeAsync）同一规则：数“可写”的行，不是“看得到”的行——
            // 全局 * 行看得到但普通用户不能删
            var writableQuery = _db.Queryable<TEntity>().ClearFilter<ISoftDelete>().Where(predicate);
            if (rowFilter != null) writableQuery = writableQuery.Where(rowFilter);
            // 只有按组织分区的实体才问会话组织：不分组织的表（如物料分类）只看行范围，会话没组织也不该拒删
            var writable = IsOrgScoped ? Scope.WritableFilter<TEntity>() : null;
            if (writable != null) writableQuery = writableQuery.Where(writable);
            var visible = await writableQuery.CountAsync();
            if (visible != all)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("要删除的记录里有不在你的数据范围内的数据。");
        }

        public virtual async Task DeleteAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            using var operationScope = ACLPlugins.Data.Security.OrganizationDataOperation.Enter(typeof(TEntity), "Delete");
            await EnsureRowInScopeAsync(entity);
            if (TryMarkSoftDeleted(entity))
            {
                await UpdateAsync(entity, cancellationToken);
                return;
            }

            await _db.Deleteable<TEntity>(entity).ExecuteCommandAsync();
        }

        public virtual async Task DeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        {
            using var operationScope = ACLPlugins.Data.Security.OrganizationDataOperation.Enter(typeof(TEntity), "Delete");
            if (EntityDeleteBehavior.UsesSoftDelete(typeof(TEntity)))
            {
                var items = await GetListAsync(predicate, cancellationToken);
                await DeleteManyAsync(items, cancellationToken);
                return;
            }

            await EnsurePredicateInScopeAsync(predicate);
            await _db.Deleteable<TEntity>().Where(predicate).ExecuteCommandAsync();
        }

        public virtual async Task DeleteManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
        {
            using var operationScope = ACLPlugins.Data.Security.OrganizationDataOperation.Enter(typeof(TEntity), "Delete");
            var list = entities?.ToList();
            if (list == null || list.Count == 0) return;

            // 软删除是逐行改标记，按条件删、批量删都走这里：同一事务里执行，不会删一半
            await InTransactionAsync(async () =>
            {
                foreach (var entity in list)
                    await DeleteAsync(entity, cancellationToken);
            });
        }

        public virtual async Task HardDeleteAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            using var operationScope = ACLPlugins.Data.Security.OrganizationDataOperation.Enter(typeof(TEntity), "Delete");
            await EnsureRowInScopeAsync(entity);
            await _db.Deleteable<TEntity>(entity).ExecuteCommandAsync();
        }

        public virtual async Task HardDeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        {
            using var operationScope = ACLPlugins.Data.Security.OrganizationDataOperation.Enter(typeof(TEntity), "Delete");
            await EnsurePredicateInScopeAsync(predicate);
            await _db.Deleteable<TEntity>().Where(predicate).ExecuteCommandAsync();
        }

        private bool TryMarkSoftDeleted(TEntity entity)
        {
            if (!EntityDeleteBehavior.UsesSoftDelete(typeof(TEntity)))
                return false;
            if (entity is not ISoftDelete || entity is not ManagedEntity managed)
                return false;

            var props = ManagedPropertyRepository.Instance.GetProperties(typeof(TEntity));
            using (ManagedEntity.SuspendValidation())
            {
                SetManaged(managed, props, nameof(ISoftDelete.IsDeleted), true);
                SetManaged(managed, props, "UpdatedAt", DateTime.UtcNow);
                if (!string.IsNullOrEmpty(_currentUser?.UserId))
                    SetManaged(managed, props, "UpdatedBy", _currentUser.UserId);
            }

            return true;
        }

        private void StampCreatedAudit(TEntity entity, bool keepEntityOrg = false)
        {
            if (entity is not ManagedEntity managed)
                return;

            var props = ManagedPropertyRepository.Instance.GetProperties(typeof(TEntity));
            using (ManagedEntity.SuspendValidation())
            {
                SetManaged(managed, props, "CreatedAt", DateTime.UtcNow);
                if (!string.IsNullOrEmpty(_currentUser?.UserId))
                    SetManaged(managed, props, "CreatedBy", _currentUser.UserId);
                if (!keepEntityOrg)
                    StampOrg(managed, props);
            }
        }

        /// <summary>新行的组织/企业一律由 <see cref="ACLPlugins.Security.OrgScope"/> 决定。</summary>
        private void StampOrg(ManagedEntity managed, IReadOnlyList<IManagedProperty> props)
        {
            if (managed is not IHasOrg and not IHasSharedOrg)
                return;

            var current = managed is IHasOrg o ? (o.OrgId, o.EnterpriseId) : (((IHasSharedOrg)managed).OrgId, ((IHasSharedOrg)managed).EnterpriseId);
            Scope.StampNew(current.Item1, current.Item2, (orgId, enterpriseId) =>
            {
                EnsureFits(orgId, nameof(IHasOrg.OrgId));
                EnsureFits(enterpriseId, nameof(IHasOrg.EnterpriseId));
                SetManaged(managed, props, nameof(IHasOrg.OrgId), orgId);
                SetManaged(managed, props, nameof(IHasOrg.EnterpriseId), enterpriseId);
            }, globalIsDefault: true);
        }

        /// <inheritdoc />
        public string ReadScopeKey
        {
            get
            {
                if (ACLPlugins.Security.DataAuthContext.IsLoadAll) return "";
                if (string.IsNullOrWhiteSpace(_currentUser?.UserId)) return "#anonymous";
                var org = string.IsNullOrWhiteSpace(_currentUser.OrgId) ? "" : _currentUser.OrgId.Trim();
                var enterprise = string.IsNullOrWhiteSpace(_currentUser.EnterpriseId) ? "" : _currentUser.EnterpriseId.Trim();
                return org + "|" + enterprise;
            }
        }

        /// <inheritdoc />
        public string? ReaderOrgId
        {
            get
            {
                if (ACLPlugins.Security.DataAuthContext.IsLoadAll) return null;
                if (string.IsNullOrWhiteSpace(_currentUser?.UserId)) return "";
                return _currentUser.OrgId?.Trim() ?? "";
            }
        }

        private ACLPlugins.Security.OrgScope Scope => ACLPlugins.Security.OrgScope.For(_currentUser);

        private static void EnsureFits(string value, string name)
        {
            if (value.Length > IHasOrg.MaxLength)
            {
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"{name} 最长 {IHasOrg.MaxLength} 位。");
            }
        }

        private void StampUpdatedAudit(ManagedEntity managed)
        {
            var props = ManagedPropertyRepository.Instance.GetProperties(typeof(TEntity));
            using (ManagedEntity.SuspendValidation())
            {
                SetManaged(managed, props, "UpdatedAt", DateTime.UtcNow);
                if (!string.IsNullOrEmpty(_currentUser?.UserId))
                    SetManaged(managed, props, "UpdatedBy", _currentUser.UserId);
            }
        }

        private static void SetManaged(ManagedEntity entity, IReadOnlyList<IManagedProperty> props, string name, object? value)
        {
            var property = props.FirstOrDefault(p => p.Name == name);
            if (property != null)
                entity.SetPropertyValue(property, value);
        }

        public async Task<int> GetCountAsync(CancellationToken cancellationToken = default)
        {
            return await (await ReadQueryAsync()).CountAsync();
        }

        public async Task<int> GetCountAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        {
            return await (await ReadQueryAsync()).Where(predicate).CountAsync();
        }

        public async Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        {
            return await (await ReadQueryAsync()).Where(predicate).AnyAsync(cancellationToken);
        }

        public async Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        {
            using (ManagedEntity.SuspendTracking())
            {
                return Attach(await (await ReadQueryAsync()).Where(predicate).FirstAsync(cancellationToken), markOld: true);
            }
        }

        public async Task<List<TResult>> SelectAsync<TResult>(
            Expression<Func<TEntity, bool>> predicate,
            Expression<Func<TEntity, TResult>> selector,
            CancellationToken cancellationToken = default)
        {
            using (ManagedEntity.SuspendTracking())
            {
                return await (await ReadQueryAsync()).Where(predicate).Select(selector).ToListAsync(cancellationToken);
            }
        }

        public IQueryable<TEntity> GetQueryable()
        {
            throw new NotSupportedException("SqlSugar 仓储不支持 IQueryable 延迟查询，请使用 GetListAsync(predicate) 或 GetPagedListAsync。");
        }

        /// <summary>
        /// int 自增主键用 RETURNING / last_insert_rowid 取回，按装载写回实体，不标脏。
        /// 标脏会让随后的更新去改自增列。long 雪花在插入前已经在实体上，不能走这条只返回 int 的路径。
        /// int? 的底层类型也是 int，装箱后的值由属性装载时的类型转换收下。
        /// </summary>
        private async Task InsertRowAsync(TEntity entity)
        {
            if (DatabaseIntIdentity() == null)
            {
                await _db.Insertable(entity).ExecuteCommandAsync();
                return;
            }

            var generated = await _db.Insertable(entity).ExecuteReturnIdentityAsync();
            if (entity is ManagedEntity managed)
            {
                var identity = ManagedPropertyRepository.Instance.GetIdentityProperty(typeof(TEntity));
                if (identity != null)
                    managed.LoadPropertyValue(identity, generated);
            }
        }

        private EntityColumnInfo? DatabaseIntIdentity()
        {
            var column = _db.EntityMaintenance.GetEntityInfo<TEntity>().Columns
                .FirstOrDefault(c => c.IsPrimarykey && c.IsIdentity);
            if (column?.PropertyInfo == null)
                return null;

            var type = Nullable.GetUnderlyingType(column.PropertyInfo.PropertyType) ?? column.PropertyInfo.PropertyType;
            return type == typeof(int) ? column : null;
        }

        /// <summary>
        /// 客户端主键生成：long 主键且未赋值时写入 Snowflake；int 主键保持 0，交由数据库自增。
        /// </summary>
        private static void EnsureClientGeneratedId(TEntity entity)
        {
            if (entity is not ManagedEntity managed)
                return;

            var identity = ManagedPropertyRepository.Instance.GetIdentityProperty(typeof(TEntity));
            if (identity == null)
                return;

            var type = Nullable.GetUnderlyingType(identity.PropertyType) ?? identity.PropertyType;
            if (type == typeof(long))
            {
                if (ManagedEntity.IsEmptyKey(managed.GetId()))
                    managed.SetPropertyValue(identity, EntityRuntime.NextLongId());
            }
            else if (type == typeof(int))
            {
                managed.SetPropertyValue(identity, 0);
            }
        }

        /// <summary>
        /// 判断托管属性名是否对应一个真实的数据库列（排除 [NotMapped] 的导航/子列表属性）。
        /// </summary>
        private static bool IsMappedColumn(string propertyName)
        {
            var snapshot = ManagedPropertyRepository.Instance.GetSnapshot(typeof(TEntity));
            if (snapshot.Properties.Count > 0)
                return snapshot.IsMappedColumn(propertyName);

            var prop = typeof(TEntity).GetProperty(propertyName);
            if (prop == null) return false;
            return !Attribute.IsDefined(prop, typeof(NotMappedAttribute));
        }
    }
}
