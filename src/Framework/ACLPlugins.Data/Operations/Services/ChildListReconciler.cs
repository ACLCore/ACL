using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Operations.Utils;
using ACLPlugins.Data.Security;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace ACLPlugins.Data.Operations.Services
{
    /// <summary>
    /// 子表对账器。
    /// 负责聚合根保存场景下 1:N 子表列表的按需提取，以及对照库里子行给出增/改/删计划；写入由 DataOperations 逐行执行。
    /// </summary>
    public class ChildListReconciler
    {
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, List<ChildListData>> _nested = new();

        public IEnumerable<Type> TransactionTypes(IEnumerable<ChildListData> lists)
        {
            foreach (var list in lists)
            {
                yield return list.ChildType;
                foreach (var item in list.Items)
                    if (item != null && _nested.TryGetValue(item, out var children))
                        foreach (var type in TransactionTypes(children)) yield return type;
            }
        }

        /// <summary>
        /// 利用实体上已注册的 1:N 列表属性（IListProperty），从原始 JSON 中按名称提取子表数据，并同步挂载到父实体上供保存规则读取。
        /// </summary>
        public List<ChildListData> ExtractChildren(ManagedEntity entity, JsonElement payload, JsonSerializerOptions jsonOptions)
        {
            var result = new List<ChildListData>();
            if (payload.ValueKind != JsonValueKind.Object) return result;
            // The same explicit child-edit contract applies at every level and to every save entry.
            if (!payload.TryGetProperty("__editedChildren", out var edited)) return result;
            if (edited.ValueKind != JsonValueKind.Array || edited.EnumerateArray().Any(x =>
                x.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(x.GetString())))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("编辑的子表必须为字段名数组。");
            var includedProperties = new HashSet<string>(edited.EnumerateArray().Select(x => x.GetString()!), StringComparer.OrdinalIgnoreCase);

            var listProps = ManagedPropertyRepository.Instance.GetProperties(entity.GetType())
                .OfType<IListProperty>().ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
            // 快照可以包含未编辑的只读关联；显式写入意图必须全部有效，不能部分成功。
            foreach (var name in includedProperties)
            {
                if (!listProps.TryGetValue(name, out var property))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("编辑的子表 {0} 不存在。", name);
                if (!property.IsAggregate)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("子表 {0} 是只读关联，不能随当前记录保存。", name);
            }
            foreach (var lp in listProps.Values)
            {
                // 未声明编辑的关联快照不参与保存。
                if (!lp.IsAggregate || !includedProperties.Contains(lp.Name)) continue;
                if (!TryGetPropertyCaseInsensitive(payload, lp.Name, out var childElement) || childElement.ValueKind != JsonValueKind.Array)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("编辑的子表 {0} 必须提交数组，清空时提交空数组。", lp.Name);
                var listType = typeof(List<>).MakeGenericType(lp.ListEntityType);
                var items = (IList?)JsonSerializer.Deserialize(childElement.GetRawText(), listType, jsonOptions);
                if (items == null) continue;
                using (ManagedEntity.SuspendValidation())
                    entity.SetPropertyValue(lp, items);
                result.Add(new ChildListData(lp.ListEntityType, items));
                var rows = childElement.EnumerateArray().ToArray();
                for (var i = 0; i < items.Count; i++)
                    if (items[i] is ManagedEntity childEntity)
                        _nested.Add(childEntity, ExtractChildren(childEntity, rows[i], jsonOptions));
            }
            return result;
        }

        public List<ChildListData> ExtractChildren(Type entityType, JsonElement payload, JsonSerializerOptions jsonOptions)
        {
            var entity = (ManagedEntity)Activator.CreateInstance(entityType)!;
            return ExtractChildren(entity, payload, jsonOptions);
        }

        /// <summary>In-process callers submit only aggregate collections already loaded on their entity.</summary>
        public List<ChildListData> ExtractLoadedChildren(ManagedEntity entity)
        {
            var result = new List<ChildListData>();
            foreach (var property in ManagedPropertyRepository.Instance.GetProperties(entity.GetType()).OfType<IListProperty>())
            {
                if (!property.IsAggregate || !entity.HasLoadedProperty(property)
                    || entity.GetPropertyValue(property) is not IList items) continue;
                result.Add(new ChildListData(property.ListEntityType, items));
                foreach (var child in items.OfType<ManagedEntity>())
                {
                    _nested.Remove(child);
                    _nested.Add(child, ExtractLoadedChildren(child));
                }
            }
            return result;
        }

        /// <summary>
        /// 子表对账：对照库里这个父记录下的子行，给出每一行要执行的动作和原行。只读库，不写库、不校验、不调规则。
        /// 规则：只读当前用户范围内的子行，看不到的行不当成已删除；提交的 Id 必须属于这个父记录；
        /// <see cref="ChildSync.Replace"/> 时库里有、本次没提交的子行删除；复制模式全部按新增；列值没变的行不再写。
        /// </summary>
        internal async Task<List<ChildRowPlan<TChild>>> PlanAsync<TChild>(object parentId, IList items, bool copyMode, ChildSync sync,
            IServiceProvider serviceProvider) where TChild : ManagedEntity, new()
        {
            var repo = serviceProvider.GetRequiredService<IRepository<TChild>>();

            var fkProp = ManagedPropertyRepository.Instance.GetProperties(typeof(TChild))
                             .OfType<IRefIdProperty>()
                             .FirstOrDefault(p => p.ReferenceType == ReferenceType.Parent)
                         ?? throw new InvalidOperationException($"在实体 {typeof(TChild).Name} 中找不到 ReferenceType.Parent 的外键声明。");

            var fkClrProp = typeof(TChild).GetProperty(fkProp.Name)
                            ?? throw new InvalidOperationException($"实体 {typeof(TChild).Name} 上不存在外键属性 {fkProp.Name}。");

            var typedParentId = Convert.ChangeType(parentId, Nullable.GetUnderlyingType(fkClrProp.PropertyType) ?? fkClrProp.PropertyType);

            var param = Expression.Parameter(typeof(TChild), "c");
            var predicate = Expression.Lambda<Func<TChild, bool>>(
                Expression.Equal(Expression.Property(param, fkClrProp), Expression.Constant(typedParentId, fkClrProp.PropertyType)),
                param);

            IList<TChild> existing;
            if (Pipeline.SaveScope.IsNew(serviceProvider, parentId))
            {
                existing = Array.Empty<TChild>();
            }
            else
            {
                // 只加载当前用户看得到的子行：看不到的行不在前端提交的列表里，不能被当成“已删除”去删，
                // 否则行过滤一开，含别人子行的单子就存不了。看不到的行原样保留。
                var rowFilter = await EntityRowFilters.GetAsync<TChild>(serviceProvider);
                if (rowFilter != null) predicate = EntityRowFilters.And(predicate, rowFilter);
                existing = await repo.GetListAsync(predicate);
            }
            var existingById = new Dictionary<object, TChild>();
            foreach (var old in existing)
            {
                var oldId = EntityIdHelper.GetIdValue(old);
                if (oldId != null) existingById[oldId] = old;
            }
            var columns = PersistedColumns<TChild>(serviceProvider);

            var payloadIds = new HashSet<object>();
            foreach (var item in items)
            {
                if (item == null) continue;
                var id = EntityIdHelper.GetIdValue(item);
                if (id != null && !EntityIdHelper.IsDefaultIdValue(id))
                {
                    payloadIds.Add(id);
                }
            }

            var plan = new List<ChildRowPlan<TChild>>();

            // 1. 数据库中存在但本次未提交的子记录 → 删除（只在提交的是全量时）
            if (sync == ChildSync.Replace)
            {
                foreach (var old in existing)
                {
                    var oldId = EntityIdHelper.GetIdValue(old);
                    if (oldId != null && payloadIds.Contains(oldId)) continue;
                    plan.Add(new(old, DataAction.Delete, old, true, Array.Empty<ChildListData>()));
                }
            }

            // 2. 提交上来的子记录：Id == 0 → 新增，Id > 0 → 修改（Copy 模式强制全部按新增）
            foreach (TChild child in items)
            {
                if (child == null) continue;
                if (copyMode) EntityIdHelper.ResetId(child);
                fkClrProp.SetValue(child, typedParentId);

                var childId = EntityIdHelper.GetIdValue(child);
                var childAction = DataSaveExecutor.ResolveAction(child, null);

                TChild? original = null;
                if (childAction == DataAction.Update && childId != null)
                {
                    // 提交的 Id 必须是这个父记录下已有的子行，不能借子表改别的父记录的行。
                    if (!existingById.TryGetValue(childId, out original))
                        throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("子表行不属于当前记录，不能改到别的记录名下。");
                }

                // 编辑弹窗会把整张子表原样提交回来；没改过的行不再走 OnSaving/Update，
                // 免得重复写审计、重复校验本来就没动的关联（例如组织管理员看得到但管不了的行）。
                var unchanged = original != null && SameColumns(columns, original, child);

                plan.Add(new(child, childAction, original, !unchanged,
                    _nested.TryGetValue(child, out var nested) ? nested : Array.Empty<ChildListData>()));
            }
            return plan;
        }

        private static readonly HashSet<string> _auditColumns = new(StringComparer.OrdinalIgnoreCase)
        {
            "CreatedAt", "CreatedBy", "CreatedTime", "UpdatedAt", "UpdatedBy", "UpdatedTime",
            "ModifiedAt", "ModifiedBy", "IsDeleted", "DeletedAt", "DeletedBy", "RowVersion", "ETag"
        };

        private static List<PropertyInfo> PersistedColumns<TChild>(IServiceProvider sp)
        {
            var db = sp.GetService<SqlSugar.ISqlSugarClient>();
            if (db != null)
            {
                return db.EntityMaintenance.GetEntityInfo(typeof(TChild)).Columns
                    .Where(c => !c.IsIgnore && c.PropertyInfo != null && !_auditColumns.Contains(c.PropertyName))
                    .Select(c => c.PropertyInfo)
                    .ToList();
            }
            // 没有 SqlSugar（纯内存测试）时退回：可读写的标量属性。
            return typeof(TChild).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0
                            && (p.PropertyType.IsValueType || p.PropertyType == typeof(string))
                            && !_auditColumns.Contains(p.Name))
                .ToList();
        }

        private static bool SameColumns(List<PropertyInfo> columns, object stored, object submitted)
        {
            if (columns.Count == 0) return false;
            foreach (var col in columns)
            {
                if (!Equals(col.GetValue(stored), col.GetValue(submitted))) return false;
            }
            return true;
        }

        private static bool TryGetPropertyCaseInsensitive(JsonElement obj, string name, out JsonElement value)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
            value = default;
            return false;
        }
    }

    /// <summary>提交的子表是全量还是增量。</summary>
    internal enum ChildSync
    {
        /// <summary>全量：库里有、本次没提交的子行删除。页面保存、批量保存、导入用。</summary>
        Replace,

        /// <summary>增量：只增改，不删。服务端聚合保存用，手里的聚合常常只放了新行。</summary>
        Upsert,
    }

    /// <summary>对账给出的一个子行：要执行的动作、库里的原行、要不要写（列值没变不写），以及它自己的子列表。</summary>
    internal sealed record ChildRowPlan<TChild>(TChild Row, DataAction Action, TChild? Original, bool Write,
        IReadOnlyList<ChildListData> Children) where TChild : ManagedEntity;

    /// <summary>
    /// 子表列表数据包装类。
    /// </summary>
    public sealed class ChildListData
    {
        public ChildListData(Type childType, IList items)
        {
            ChildType = childType;
            Items = items;
        }

        public Type ChildType { get; }
        public IList Items { get; }
    }
}
