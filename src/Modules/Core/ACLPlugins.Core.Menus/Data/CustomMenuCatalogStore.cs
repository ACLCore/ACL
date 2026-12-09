using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Menus.Data
{
    /// <summary>
    /// 用 SYS_MENU 固定字段行持久化侧栏菜单树。
    /// </summary>
    public sealed class CustomMenuCatalogStore : ICustomMenuCatalogStore
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public CustomMenuCatalogStore(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public async Task<List<MenuNode>> LoadAsync()
        {
            using var scope = _scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IRepository<SysMenu>>();
            var tree = BuildTree(await repo.GetListAsync());
            // 仅内存规范化，不写库（写库交给 EnsureSeededAsync / SaveAsync）
            CustomMenuCatalog.Normalize(tree);
            return tree;
        }

        public async Task EnsureSeededAsync(bool autoRegisterMenus = true, IEnumerable<MenuRegistration>? registrations = null)
        {
            using var scope = _scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IRepository<SysMenu>>();
            var tree = BuildTree(await repo.GetListAsync());
            var changed = CustomMenuCatalog.Normalize(tree);
            if (autoRegisterMenus && registrations != null)
            {
                if (CustomMenuCatalog.MergeRegistrations(tree, registrations))
                    changed = true;
            }

            if (changed)
            {
                await ReplaceAllTransactionalAsync(scope.ServiceProvider, tree);
            }
        }

        public async Task SaveAsync(List<MenuNode> tree)
        {
            ArgumentNullException.ThrowIfNull(tree);
            CustomMenuCatalog.Normalize(tree);

            using var scope = _scopeFactory.CreateScope();
            await ReplaceAllTransactionalAsync(scope.ServiceProvider, tree);
        }

        private static Task ReplaceAllTransactionalAsync(IServiceProvider sp, List<MenuNode> tree)
        {
            var uow = sp.GetRequiredService<IUnitOfWorkManager>();
            var repo = sp.GetRequiredService<IRepository<SysMenu>>();

            return uow.ExecuteTransactionAsync(async () =>
            {
                // 全量替换：必须物理删除（含已软删行），否则唯一 Code 会冲突、幽灵行会残留
                await repo.HardDeleteAsync(m => m.Id > 0);

                await InsertLevelAsync(repo, tree, parentId: 0);
            }, typeof(SysMenu));
        }

        private static List<MenuNode> BuildTree(IReadOnlyList<SysMenu> rows)
        {
            if (rows.Count == 0) return new List<MenuNode>();

            var byParent = rows
                .GroupBy(r => r.ParentId)
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToList());

            List<MenuNode> BuildChildren(long parentId)
            {
                if (!byParent.TryGetValue(parentId, out var children))
                    return new List<MenuNode>();

                return children.Select(r => new MenuNode
                {
                    Code = string.IsNullOrEmpty(r.Code) ? null : r.Code,
                    Title = r.Title ?? string.Empty,
                    DisplayName = r.DisplayName ?? string.Empty,
                    Description = r.Description ?? string.Empty,
                    Path = r.Path ?? string.Empty,
                    IconClass = r.IconClass,
                    IsSystem = r.IsSystem,
                    PermissionCode = r.PermissionCode ?? string.Empty,
                    Expanded = r.Expanded,
                    Children = BuildChildren(r.Id)
                }).ToList();
            }

            return BuildChildren(0);
        }

        private static async Task InsertLevelAsync(
            IRepository<SysMenu> repo,
            List<MenuNode> nodes,
            long parentId)
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                var entity = new SysMenu
                {
                    Code = node.Code ?? string.Empty,
                    Title = node.Title ?? string.Empty,
                    DisplayName = node.DisplayName ?? string.Empty,
                    Description = node.Description ?? string.Empty,
                    Path = CustomMenuCatalog.NormalizePath(node.Path),
                    IconClass = string.IsNullOrWhiteSpace(node.IconClass)
                        ? "fluent:folder-24-regular"
                        : node.IconClass,
                    ParentId = parentId,
                    SortOrder = i,
                    IsSystem = node.IsSystem,
                    PermissionCode = node.PermissionCode ?? string.Empty,
                    Expanded = node.Expanded
                };

                var saved = await repo.InsertAsync(entity);
                if (node.Children.Count > 0)
                {
                    await InsertLevelAsync(repo, node.Children, saved.Id);
                }
            }
        }
    }
}
