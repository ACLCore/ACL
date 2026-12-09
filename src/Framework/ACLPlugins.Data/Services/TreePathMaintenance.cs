using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using ACLPlugins.Data;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 具有 ParentId 与物化路径 IdPath（格式 /1/5/9/）的树形实体契约。
    /// </summary>
    public interface ITreePathEntity
    {
        long Id { get; set; }
        long ParentId { get; set; }
        string IdPath { get; set; }
    }

    /// <summary>
    /// 在 <see cref="ITreePathEntity"/> 基础上维护层级（Level，根为 1）与末级标记（IsLeaf）的树形实体契约。
    /// </summary>
    public interface ITreeHierarchyEntity : ITreePathEntity
    {
        int Level { get; set; }
        bool IsLeaf { get; set; }
    }

    /// <summary>
    /// 树形物化路径（IdPath / Level / IsLeaf）通用维护原语（DRY）。
    /// 各业务实体保留各自特有的业务校验，将重复的发号、部分载荷父键保留、防环、路径拼接、子孙路径重写、叶子刷新统一收敛至此处。
    /// </summary>
    public static class TreePathMaintenance
    {
        public const long RootParentId = 0;

        public static void EnsureId<T>(T entity) where T : ITreePathEntity
        {
            if (entity.Id == 0)
                entity.Id = EntityRuntime.NextLongId();
        }

        public static string PathOf<T>(T node) where T : ITreePathEntity
            => string.IsNullOrWhiteSpace(node.IdPath) || node.IdPath == "/"
                ? $"/{node.Id}/"
                : node.IdPath;

        public static string BuildIdPath<T>(long id, T? parent) where T : class, ITreePathEntity
        {
            if (parent == null || parent.Id == 0)
                return $"/{id}/";
            var prefix = PathOf(parent);
            if (!prefix.EndsWith('/'))
                prefix += "/";
            return $"{prefix}{id}/";
        }

        public static bool IsAncestorPath(string? ancestorPath, long id)
        {
            if (string.IsNullOrWhiteSpace(ancestorPath))
                return false;
            return ancestorPath.Contains($"/{id}/", StringComparison.Ordinal);
        }

        /// <summary>
        /// 修改保存的载荷可能只带部分列：未传 ParentId 时它是缺省值 0，不能当成“移到根”，按库里的上级算。
        /// 载荷里出现过的列都会标脏，显式传 ParentId=0 仍然是移到根。
        /// </summary>
        public static void KeepStoredParentIfNotSent<T>(T entity, T? stored) where T : ManagedEntity, ITreePathEntity
        {
            if (stored == null) return;
            if (entity.GetDirtyProperties().Any(p => p.Name == nameof(ITreePathEntity.ParentId))) return;
            using (ManagedEntity.SuspendTracking())
                entity.ParentId = stored.ParentId;
        }

        /// <summary>
        /// 保存时更新本节点的 Level、IdPath、IsLeaf，并在移动父节点时更新新旧父节点的 IsLeaf 及所有子孙节点的 IdPath/Level。
        /// </summary>
        public static async Task ApplyHierarchyAsync<T>(
            T entity,
            T? current,
            T? parent,
            DataAction action,
            IRepository<T> repo,
            Expression<Func<T, bool>>? scopePredicate = null)
            where T : ManagedEntity, ITreeHierarchyEntity
        {
            var oldParentId = current?.ParentId ?? 0L;
            var oldPath = current != null ? PathOf(current) : entity.IdPath;

            var level = parent == null ? 1 : parent.Level + 1;
            using (ManagedEntity.SuspendValidation())
                entity.Level = level;
            entity.IdPath = BuildIdPath(entity.Id, parent);

            var children = await repo.GetListAsync(c => c.ParentId == entity.Id);
            entity.IsLeaf = children.Count == 0;

            if (parent != null && parent.IsLeaf)
            {
                parent.IsLeaf = false;
                await repo.UpdateAsync(parent);
            }

            if (action == DataAction.Update && !string.Equals(oldPath, entity.IdPath, StringComparison.Ordinal))
                await RewriteDescendantsAsync(entity, oldPath, repo, scopePredicate);

            if (action == DataAction.Update && oldParentId != entity.ParentId && oldParentId > 0)
                await RefreshLeafAsync(oldParentId, repo, excludeId: entity.Id);
        }

        /// <summary>
        /// 批量改写被移动节点下所有子孙节点的 IdPath（若实现 <see cref="ITreeHierarchyEntity"/> 则同步重算 Level）。
        /// </summary>
        public static async Task RewriteDescendantsAsync<T>(
            T moved,
            string? oldPath,
            IRepository<T> repo,
            Expression<Func<T, bool>>? scopePredicate = null)
            where T : ManagedEntity, ITreePathEntity
        {
            if (string.IsNullOrWhiteSpace(oldPath) || oldPath == "/")
                return;

            var candidates = scopePredicate != null
                ? await repo.GetListAsync(scopePredicate)
                : await repo.GetListAsync(c => c.Id != moved.Id && c.IdPath.StartsWith(oldPath));

            var descendants = candidates.Where(c =>
                c.Id != moved.Id
                && !string.IsNullOrEmpty(c.IdPath)
                && c.IdPath.StartsWith(oldPath, StringComparison.Ordinal)).ToList();

            if (descendants.Count == 0)
                return;

            foreach (var child in descendants)
            {
                var suffix = child.IdPath[oldPath.Length..];
                child.IdPath = moved.IdPath + suffix;
                if (child is ITreeHierarchyEntity hierarchy)
                    hierarchy.Level = child.IdPath.Split('/', StringSplitOptions.RemoveEmptyEntries).Length;
            }

            await repo.UpdateManyAsync(descendants);
        }

        /// <summary>
        /// 重新统计指定父节点的剩余子节点数并刷新其 IsLeaf 状态。
        /// OnSaving/OnDelete 在落库前执行时传入 <paramref name="excludeId"/> 排除即将移走或删除的子节点。
        /// </summary>
        public static async Task RefreshLeafAsync<T>(
            long parentId,
            IRepository<T> repo,
            long? excludeId = null)
            where T : ManagedEntity, ITreeHierarchyEntity
        {
            if (parentId <= 0) return;
            var parent = await repo.FindAsync(parentId);
            if (parent == null)
                return;

            var remaining = excludeId is long skip
                ? await repo.GetCountAsync(c => c.ParentId == parentId && c.Id != skip)
                : await repo.GetCountAsync(c => c.ParentId == parentId);
            var leaf = remaining == 0;
            if (parent.IsLeaf == leaf)
                return;
            parent.IsLeaf = leaf;
            await repo.UpdateAsync(parent);
        }

        /// <summary>
        /// 修复全表历史数据的默认根节点路径（/Id/）、Level 与 IsLeaf。
        /// </summary>
        public static async Task BackfillHierarchyAsync<T>(IRepository<T> repo)
            where T : ManagedEntity, ITreeHierarchyEntity
        {
            var all = await repo.GetListAsync();
            if (all.Count == 0)
                return;

            var dirty = new List<T>();
            foreach (var row in all)
            {
                var needs = row.ParentId < 0
                    || string.IsNullOrWhiteSpace(row.IdPath)
                    || row.IdPath == "/";
                if (!needs)
                    continue;
                row.ParentId = RootParentId;
                row.Level = 1;
                row.IdPath = $"/{row.Id}/";
                dirty.Add(row);
            }

            var children = all.Where(c => c.ParentId > 0).Select(c => c.ParentId).ToHashSet();
            foreach (var row in all)
            {
                var leaf = !children.Contains(row.Id);
                if (row.IsLeaf != leaf)
                {
                    row.IsLeaf = leaf;
                    if (!dirty.Contains(row))
                        dirty.Add(row);
                }
            }

            if (dirty.Count > 0)
                await repo.UpdateManyAsync(dirty);
        }
    }
}
