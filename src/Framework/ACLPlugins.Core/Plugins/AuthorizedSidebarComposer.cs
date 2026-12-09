using System;
using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Security;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 按当前用户权限裁剪侧栏目录树（文件夹在仍有可见子节点时保留）。
    /// 传入 <c>servedPaths</c> 时，还会去掉当前没有任何插件提供的页面：
    /// 插件卸了，菜单配置留在库里，侧栏不再显示；插件装回来，菜单自动回来。
    /// </summary>
    public static class AuthorizedSidebarComposer
    {
        public static List<MenuNode> Filter(
            IEnumerable<MenuNode> roots,
            bool isAdmin,
            ISet<string> granted,
            IReadOnlyDictionary<string, string>? pathToPermission = null,
            IReadOnlySet<string>? servedPaths = null)
        {
            ArgumentNullException.ThrowIfNull(roots);
            ArgumentNullException.ThrowIfNull(granted);

            var result = new List<MenuNode>();
            foreach (var node in roots)
            {
                var filtered = FilterNode(node, isAdmin, granted, pathToPermission, servedPaths);
                if (filtered != null)
                    result.Add(filtered);
            }

            return result;
        }

        /// <summary>页面地址是否仍由某个已加载插件提供。首页始终算在。</summary>
        public static bool IsServed(string? path, IReadOnlySet<string>? servedPaths)
        {
            if (servedPaths == null) return true;
            var normalized = CustomMenuCatalog.NormalizePath(path);
            if (normalized == "/" || string.IsNullOrEmpty(normalized)) return true;
            return servedPaths.Contains(normalized);
        }

        private static MenuNode? FilterNode(
            MenuNode node,
            bool isAdmin,
            ISet<string> granted,
            IReadOnlyDictionary<string, string>? pathToPermission,
            IReadOnlySet<string>? servedPaths)
        {
            var isFolder = string.IsNullOrEmpty(node.Path);
            if (isFolder)
            {
                var children = new List<MenuNode>();
                foreach (var child in node.Children)
                {
                    var filtered = FilterNode(child, isAdmin, granted, pathToPermission, servedPaths);
                    if (filtered != null)
                        children.Add(filtered);
                }

                if (children.Count == 0)
                    return null;

                return CloneShallow(node, children);
            }

            if (!IsServed(node.Path, servedPaths))
                return null;

            if (isAdmin)
                return CloneShallow(node, node.Children);

            var permission = ResolvePermission(node, pathToPermission);
            if (string.IsNullOrWhiteSpace(permission))
            {
                // 无权限码的叶子：仅放行首页
                if (node.Path == "/" || string.IsNullOrEmpty(node.Path.Trim('/')))
                    return CloneShallow(node, Array.Empty<MenuNode>());
                return null;
            }

            if (!PermissionCodes.GrantedContains(granted, permission))
                return null;

            return CloneShallow(node, Array.Empty<MenuNode>());
        }

        private static string? ResolvePermission(
            MenuNode node,
            IReadOnlyDictionary<string, string>? pathToPermission)
        {
            if (!string.IsNullOrWhiteSpace(node.PermissionCode))
                return node.PermissionCode;

            if (pathToPermission == null || string.IsNullOrEmpty(node.Path))
                return null;

            var key = CustomMenuCatalog.NormalizePath(node.Path);
            return pathToPermission.TryGetValue(key, out var code) ? code : null;
        }

        private static MenuNode CloneShallow(MenuNode source, IEnumerable<MenuNode> children) => new()
        {
            Code = source.Code,
            Title = source.Title,
            DisplayName = source.DisplayName,
            Description = source.Description,
            Path = source.Path,
            IconClass = source.IconClass,
            Expanded = source.Expanded,
            IsSystem = source.IsSystem,
            PermissionCode = source.PermissionCode,
            Children = children.ToList()
        };
    }
}
