using System.Text.RegularExpressions;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Material.Services
{
    /// <summary>
    /// 分类树：ParentId=0 为根；IdPath/Level/IsLeaf 委托 <see cref="TreePathMaintenance"/>；已挂物料的节点不能再加子级。
    /// </summary>
    public static class CategoryTreeRules
    {
        public const long RootParentId = TreePathMaintenance.RootParentId;
        public const string TreeFilterParameter = "treeCategoryId";

        public static Task OnSavingAsync(MItemCategory entity, DataAction action, IServiceProvider sp)
            => ApplyOnSaveAsync(
                entity,
                action,
                sp.GetRequiredService<IRepository<MItemCategory>>(),
                sp.GetRequiredService<IRepository<MItem>>());

        private static readonly Regex TreeFilterRegex = new(
            @"\btreeCategoryId\s+eq\s+(\d+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool TryReadTreeCategoryId(string? filter, out long id)
        {
            id = 0;
            if (string.IsNullOrWhiteSpace(filter))
                return false;
            var match = TreeFilterRegex.Match(filter);
            if (!match.Success)
                return false;
            return long.TryParse(match.Groups[1].Value, out id) && id > 0;
        }

        public static void EnsureId(MItemCategory entity) => TreePathMaintenance.EnsureId(entity);

        public static string BuildIdPath(long id, MItemCategory? parent) => TreePathMaintenance.BuildIdPath(id, parent);

        public static async Task ApplyOnSaveAsync(
            MItemCategory entity,
            DataAction action,
            IRepository<MItemCategory> categories,
            IRepository<MItem> items)
        {
            if (action == DataAction.Delete)
            {
                await ApplyOnDeleteAsync(entity, categories, items);
                return;
            }

            if (entity.Code != null)
                entity.Code = entity.Code.Trim();
            if (entity.Name != null)
                entity.Name = entity.Name.Trim();

            TreePathMaintenance.EnsureId(entity);

            MItemCategory? current = action == DataAction.Update
                ? await categories.FindAsync(entity.Id)
                : null;
            TreePathMaintenance.KeepStoredParentIfNotSent(entity, current);

            if (entity.ParentId == entity.Id)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("不能将分类挂到自己下面。");

            MItemCategory? parent = null;
            if (entity.ParentId > 0)
            {
                parent = await categories.FindAsync(entity.ParentId);
                if (parent == null || parent.IsDeleted)
                    throw new ACLPlugins.Abstractions.Routing.NotFoundException("父级分类不存在或已删除。");
                if (!parent.IsEnabled)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"父级分类「{parent.Code}」已停用。");
                if (TreePathMaintenance.IsAncestorPath(TreePathMaintenance.PathOf(parent), entity.Id))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("不能将分类挂到自己的子孙下面。");

                if (action is DataAction.Insert or DataAction.Copy)
                {
                    var hanging = await items.GetCountAsync(x => x.CategoryId == parent.Id);
                    if (hanging > 0)
                        throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(
                            $"分类「{parent.Code}」已有物料，不能再增加子级。请先把物料改挂到叶子节点。");
                }

                if (parent.ItemType != null && entity.ItemType != null && parent.ItemType != entity.ItemType)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("子分类的适用形态必须与父级一致，或留空继承。");

                if (entity.ItemType == null)
                    entity.ItemType = parent.ItemType;
            }

            await TreePathMaintenance.ApplyHierarchyAsync(entity, current, parent, action, categories);
        }

        public static async Task ApplyOnDeleteAsync(
            MItemCategory entity,
            IRepository<MItemCategory> categories,
            IRepository<MItem> items)
        {
            var childCount = await categories.GetCountAsync(c => c.ParentId == entity.Id);
            if (childCount > 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"不允许删除，[{entity.Code}]存在子分类。");

            await MItemRules.EnsureCategoryUnusedAsync(entity, items);

            var parentId = entity.ParentId;
            if (parentId == 0 && entity.Id > 0)
                parentId = (await categories.FindAsync(entity.Id))?.ParentId ?? 0;

            if (parentId > 0)
                await TreePathMaintenance.RefreshLeafAsync(parentId, categories, excludeId: entity.Id);
        }

        public static Task BackfillAsync(IRepository<MItemCategory> categories)
            => TreePathMaintenance.BackfillHierarchyAsync(categories);
    }
}
