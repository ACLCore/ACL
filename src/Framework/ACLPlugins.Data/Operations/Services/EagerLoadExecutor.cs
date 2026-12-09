using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Operations.Utils;
using ACLPlugins.Data.Security;
using SqlSugar;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading.Tasks;

namespace ACLPlugins.Data.Operations.Services
{
    /// <summary>
    /// 贪婪预加载执行器。
    /// 负责按声明在主查询完成后批量预加载 ManagedEntity 相关的 1:N 子表列表。
    /// 已对 MethodInfo 查找与属性读写进行 Expression.Compile 委托缓存优化。
    /// </summary>
    public class EagerLoadExecutor
    {
        // 缓存子表查询委托：(db, refIdPropName, parentIds) -> Task<IList>
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Type, Func<ISqlSugarClient, string, IEnumerable, IServiceProvider?, bool, Task<IList>>> _childQueryInvokers = new();

        // 缓存强类型 List<TChild> 工厂委托
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Type, Func<IList>> _listFactoryCache = new();

        // 缓存属性的动态编译 Getter/Setter 委托（按 Type + PropertyName）
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<(Type, string), Func<object, object?>> _getterCache = new();
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<(Type, string), Action<object, object?>> _setterCache = new();

        private static readonly MethodInfo ExecuteAsyncOpen =
            typeof(EagerLoadExecutor).GetMethod(nameof(ExecuteAsync))!;

        /// <summary>
        /// 批量为父实体列表预加载由 includes 指定的子表列表。
        /// 路径按点分段：先批量装本层，再对已装载的子实体递归装剩余段（Details.Values）。
        /// </summary>
        public async Task ExecuteAsync<T>(ISqlSugarClient db, List<T> parentList, List<string>? includes, IServiceProvider? sp = null, bool requireComplete = false) where T : ManagedEntity
        {
            if (db == null || parentList == null || parentList.Count == 0 || includes == null || includes.Count == 0)
                return;

            var byHead = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in includes)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var path = raw.Trim();
                var dot = path.IndexOf('.');
                var head = dot < 0 ? path : path[..dot];
                if (!byHead.TryGetValue(head, out var tails))
                {
                    tails = new List<string>();
                    byHead[head] = tails;
                }
                if (dot < 0) continue;
                var tail = path[(dot + 1)..].Trim();
                if (tail.Length == 0) continue;
                if (!tails.Exists(t => string.Equals(t, tail, StringComparison.OrdinalIgnoreCase)))
                    tails.Add(tail);
            }

            foreach (var (head, tails) in byHead)
            {
                var propInfo = typeof(T).GetProperty(head, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance);
                if (propInfo == null) continue;

                var propType = propInfo.PropertyType;
                if (!propType.IsGenericType || !typeof(IEnumerable).IsAssignableFrom(propType)) continue;

                var childType = propType.GetGenericArguments().FirstOrDefault();
                if (childType == null || !typeof(ManagedEntity).IsAssignableFrom(childType)) continue;

                await BatchLoadChildListAsync(db, parentList, propInfo, childType, sp, requireComplete).ConfigureAwait(false);
                if (tails.Count == 0) continue;

                var listMeta = ManagedPropertyRepository.Instance.GetProperties(typeof(T))
                    .OfType<IListProperty>()
                    .Cast<IManagedProperty>()
                    .FirstOrDefault(p => string.Equals(p.Name, propInfo.Name, StringComparison.OrdinalIgnoreCase));
                if (listMeta == null) continue;

                var children = new List<ManagedEntity>();
                foreach (var parent in parentList)
                {
                    if (parent.GetPropertyValue(listMeta) is not IEnumerable loaded) continue;
                    foreach (var item in loaded)
                        if (item is ManagedEntity child) children.Add(child);
                }
                if (children.Count == 0) continue;

                await ExecuteNestedAsync(db, childType, children, tails, sp, requireComplete).ConfigureAwait(false);
            }
        }

        private async Task ExecuteNestedAsync(
            ISqlSugarClient db, Type childType, List<ManagedEntity> children, List<string> includes, IServiceProvider? sp, bool requireComplete)
        {
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(childType))!;
            foreach (var child in children)
                if (childType.IsInstanceOfType(child)) list.Add(child);
            if (list.Count == 0) return;

            var task = (Task)ExecuteAsyncOpen.MakeGenericMethod(childType)
                .Invoke(this, new object?[] { db, list, includes, sp, requireComplete })!;
            await task.ConfigureAwait(false);
        }

        private async Task BatchLoadChildListAsync<T>(ISqlSugarClient db, List<T> parentList, PropertyInfo childListProp, Type childType, IServiceProvider? sp, bool requireComplete) where T : ManagedEntity
        {
            var listMeta = ManagedPropertyRepository.Instance.GetProperties(typeof(T))
                .OfType<IListProperty>()
                .Cast<IManagedProperty>()
                .FirstOrDefault(p => string.Equals(p.Name, childListProp.Name, StringComparison.OrdinalIgnoreCase));
            var listFactory = _listFactoryCache.GetOrAdd(childType, CreateListFactory);

            void Assign(T parent, IList children)
            {
                if (listMeta != null)
                    parent.LoadPropertyValue(listMeta, children);
                else
                    GetOrCompileSetter(typeof(T), childListProp.Name)(parent, children);
            }

            void AssignEmptyAll()
            {
                foreach (var parent in parentList)
                    Assign(parent, listFactory());
            }

            var childProperties = ManagedPropertyRepository.Instance.GetProperties(childType);
            var refIdProp = childProperties.OfType<IRefIdProperty>().FirstOrDefault(p => p.ReferenceType == ReferenceType.Parent);
            if (refIdProp == null)
            {
                AssignEmptyAll();
                return;
            }

            // 使用 EntityIdHelper 的动态编译委托读取父表 Id（零反射）
            var parentIds = parentList
                .Select(x => EntityIdHelper.GetIdValue(x))
                .Where(id => id != null)
                .Distinct()
                .ToList();
            if (parentIds.Count == 0)
            {
                AssignEmptyAll();
                return;
            }

            // 使用预编译表达式委托执行子表 In 查询（零反射）
            var queryInvoker = _childQueryInvokers.GetOrAdd(childType, CreateChildQueryInvoker);
            var allChildren = await queryInvoker(db, refIdProp.Name, parentIds, sp, requireComplete).ConfigureAwait(false);
            if (allChildren == null)
            {
                AssignEmptyAll();
                return;
            }

            // 使用动态编译委托读取子表外键值（零反射）
            var fkGetter = GetOrCompileGetter(childType, refIdProp.Name);

            var childrenGrouped = new Dictionary<object, IList>();
            foreach (var child in allChildren)
            {
                if (child == null) continue;
                var fkVal = fkGetter(child);
                if (fkVal != null)
                {
                    if (!childrenGrouped.TryGetValue(fkVal, out var childList))
                    {
                        childList = listFactory();
                        childrenGrouped[fkVal] = childList;
                    }
                    childList.Add(child);
                }
            }

            foreach (var parent in parentList)
            {
                var pId = EntityIdHelper.GetIdValue(parent);
                if (pId != null && childrenGrouped.TryGetValue(pId, out var childList))
                    Assign(parent, childList);
                else
                    Assign(parent, listFactory());
            }
        }

        private static Func<ISqlSugarClient, string, IEnumerable, IServiceProvider?, bool, Task<IList>> CreateChildQueryInvoker(Type childType)
        {
            var childProperties = ManagedPropertyRepository.Instance.GetProperties(childType);
            var refIdProp = childProperties.OfType<IRefIdProperty>().FirstOrDefault(p => p.ReferenceType == ReferenceType.Parent);
            var fkClrProp = childType.GetProperty(refIdProp!.Name)!;
            var fkType = Nullable.GetUnderlyingType(fkClrProp.PropertyType) ?? fkClrProp.PropertyType;

            var helperMethod = typeof(EagerLoadExecutor).GetMethod(nameof(QueryChildrenInternalAsync), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(childType, fkType);

            var pDb = Expression.Parameter(typeof(ISqlSugarClient), "db");
            var pProp = Expression.Parameter(typeof(string), "prop");
            var pIds = Expression.Parameter(typeof(IEnumerable), "ids");
            var pSp = Expression.Parameter(typeof(IServiceProvider), "sp");

            var pComplete = Expression.Parameter(typeof(bool), "requireComplete");
            var call = Expression.Call(helperMethod, pDb, pProp, pIds, pSp, pComplete);
            return Expression.Lambda<Func<ISqlSugarClient, string, IEnumerable, IServiceProvider?, bool, Task<IList>>>(call, pDb, pProp, pIds, pSp, pComplete).Compile();
        }

        private static async Task<IList> QueryChildrenInternalAsync<TChild, TKey>(ISqlSugarClient db, string fkPropName, IEnumerable parentIds, IServiceProvider? sp, bool requireComplete) where TChild : class, new()
        {
            var childDb = SqlSugarDbRouter.Resolve(db, typeof(TChild));
            var typedIds = parentIds.Cast<object>().Select(id => (object)(TKey)Convert.ChangeType(id, typeof(TKey))).Distinct().ToList();
            var fkProp = typeof(TChild).GetProperty(fkPropName)!;
            var all = new List<TChild>();
            var expected = 0;
            foreach (var chunk in typedIds.Chunk(SqlInList.MaxItems))
            {
                var query = childDb.Queryable<TChild>().Where(SqlInList.ContainsExpression<TChild>(fkProp, chunk));
                if (EntityDeleteBehavior.UsesSoftDelete(typeof(TChild)) && !DataQueryExecutor.HasSoftDeleteTableFilter(childDb))
                {
                    var row = Expression.Parameter(typeof(TChild), "row");
                    query = query.Where(Expression.Lambda<Func<TChild, bool>>(
                        Expression.Equal(Expression.Property(row, nameof(ISoftDelete.IsDeleted)), Expression.Constant(false)), row));
                }
                if (requireComplete)
                    expected += await query.Clone().CountAsync().ConfigureAwait(false);
                // 子表同样套行过滤：能看父单据不代表能看子表里范围外的行。
                if (sp != null)
                    query = await EntityRowFilters.ApplyAsync(query, sp).ConfigureAwait(false);
                using (ManagedEntity.SuspendTracking())
                {
                    all.AddRange(await query.ToListAsync().ConfigureAwait(false));
                }
            }
            if (requireComplete && all.Count != expected)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("当前数据范围不能完整读取此集合，无法替换选择。");
            return all;
        }

        private static Func<IList> CreateListFactory(Type itemType)
        {
            var listType = typeof(List<>).MakeGenericType(itemType);
            var newExpr = Expression.New(listType);
            return Expression.Lambda<Func<IList>>(newExpr).Compile();
        }

        /// <summary>
        /// 动态编译属性 Getter 委托（缓存）。
        /// </summary>
        private static Func<object, object?> GetOrCompileGetter(Type type, string propertyName)
        {
            return _getterCache.GetOrAdd((type, propertyName), key =>
            {
                var prop = key.Item1.GetProperty(key.Item2, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance);
                if (prop == null || !prop.CanRead) return _ => null;

                var param = Expression.Parameter(typeof(object), "e");
                var cast = Expression.Convert(param, key.Item1);
                var propAccess = Expression.Property(cast, prop);
                var convert = Expression.Convert(propAccess, typeof(object));

                return Expression.Lambda<Func<object, object?>>(convert, param).Compile();
            });
        }

        /// <summary>
        /// 动态编译属性 Setter 委托（缓存）。
        /// </summary>
        private static Action<object, object?> GetOrCompileSetter(Type type, string propertyName)
        {
            return _setterCache.GetOrAdd((type, propertyName), key =>
            {
                var prop = key.Item1.GetProperty(key.Item2, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance);
                if (prop == null || !prop.CanWrite) return (_, _) => { };

                var entityParam = Expression.Parameter(typeof(object), "e");
                var valueParam = Expression.Parameter(typeof(object), "v");
                var castEntity = Expression.Convert(entityParam, key.Item1);
                var castValue = Expression.Convert(valueParam, prop.PropertyType);
                var propAccess = Expression.Property(castEntity, prop);
                var assign = Expression.Assign(propAccess, castValue);

                return Expression.Lambda<Action<object, object?>>(assign, entityParam, valueParam).Compile();
            });
        }
    }
}
