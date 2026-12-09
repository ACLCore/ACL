using System;
using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Security;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 侧栏菜单树规范化：始终有一个<strong>不展示</strong>的超级根（SuperRoot），
    /// 其下为一级 Root（系统/仪表盘…），再下为 Folder / Module。
    /// 具体业务页由各模块 <see cref="IMenuRegistrar"/> 在 AutoRegisterMenus 开启时合并。
    /// </summary>
    public static partial class CustomMenuCatalog
    {
        public const string CatalogCode = "sidebar";

        // ---- SuperRoot（隐式总根）----
        public const string SuperRootCode = "sys.app-root";
        public const string SuperRootTitle = "ACL系统";

        // ---- Root（一级分区）----
        public const string SystemRootCode = "sys.system";
        public const string MasterDataRootCode = "sys.masterdata";
        public const string ReportsRootCode = "sys.reports";
        public const string LogsRootCode = "sys.logs";

        // ---- Folder ----
        public const string SecurityFolderCode = "sys.system.security";
        public const string SystemSettingsFolderCode = "sys.system.settings";
        /// <summary>系统 → 数据模型：模型定义、层级分类（模型数据在模型定义页签内）。</summary>
        public const string DataModelFolderCode = "sys.system.datamodel";

        // ---- Module（页面）----
        public const string DashboardModuleCode = "sys.dashboard";
        /// <summary>一级页面：AI 聊天（插件登记，非平台骨架）。</summary>
        public const string ChatModuleCode = "sys.chat";
        public const string UsersModuleCode = "sys.system.security.users";
        public const string RolesModuleCode = "sys.system.security.roles";
        public const string UserGroupsModuleCode = "sys.system.security.usergroups";
        public const string OrgsModuleCode = "sys.system.security.orgs";
        public const string RbacAuditModuleCode = "sys.system.security.rbacaudit";
        public const string LoginLogModuleCode = "sys.system.security.loginlog";
        public const string MenuBuilderModuleCode = "sys.system.settings.menus";
        /// <summary>系统 → 系统设置 → 基础设置（系统名/LOGO/语言/时区）。</summary>
        public const string GeneralSettingsModuleCode = "sys.system.settings.general";
        public const string CodeRuleModuleCode = "sys.system.settings.coderule";
        public const string AttachmentsModuleCode = "sys.system.settings.attachments";
        public const string ModelDefinitionModuleCode = "sys.system.datamodel.definition";
        /// <summary>已并入模型定义页签，侧栏不再单独挂菜单（旧库 Normalize 时删掉）。</summary>
        public const string ModelDataModuleCode = "sys.system.datamodel.data";
        /// <summary>系统 → 数据模型 → 层级分类（Taxonomy：术语树可拖拽改父级）。</summary>
        public const string TaxonomyModuleCode = "sys.system.datamodel.taxonomy";
        /// <summary>一级页面：当前用户的站内信。</summary>
        public const string InAppInboxModuleCode = "sys.inbox";
        public const string UnitsModuleCode = "sys.masterdata.unit";
        /// <summary>系统 → 系统设置 → 页面业务配置（各页 UsePageConfig 声明汇总，只读）。</summary>
        public const string PageConfigModuleCode = "sys.system.settings.pageconfig";
        public const string SupplierModuleCode = "sys.masterdata.supplier";
        public const string MItemModuleCode = "sys.masterdata.mitem";
        public const string MItemCategoryModuleCode = "sys.masterdata.mitemcategory";
        public const string MItemPropertyDefinitionModuleCode = "sys.masterdata.mitempropdef";
        /// <summary>系统 → 插件 目录：插件列表、模块定义、插件日志。</summary>
        public const string PluginsFolderCode = "sys.system.plugins";
        public const string PluginListModuleCode = "sys.system.plugins.list";
        /// <summary>系统 → 插件 → 模块定义（扫描出的页面、按钮、接口、AI 工具）。</summary>
        public const string ModuleDefinitionModuleCode = "sys.system.plugins.modules";
        /// <summary>插件日志：每次上传/停用/启用/回滚前后各插件 DLL 版本的变化。</summary>
        public const string PluginLogModuleCode = "sys.system.plugins.log";

        /// <summary>
        /// 已经不存在的旧 Code：库里还留着的节点在 <see cref="Normalize"/> 时删掉，新 Code 由模块登记重新合并进来。
        /// 「插件记录」曾短暂直接挂在系统根下，现已并入插件目录；「回收站」随卸载功能一起去掉了。
        /// 「我的用户组」自助页已删除，旧库里的系统菜单在规范化时清掉。
        /// </summary>
        private static readonly HashSet<string> RetiredCodes = new(StringComparer.Ordinal)
        {
            "sys.system.pluginlog",
            "sys.system.plugins.recyclebin",
            "sys.system.security.mygroups",
            "sys.masterdata.pageconfig",
            ModelDataModuleCode
        };

        private static readonly HashSet<string> ProtectedCodes = new(StringComparer.Ordinal)
        {
            SuperRootCode,
            DashboardModuleCode,
            ChatModuleCode,
            MenuBuilderModuleCode,
            PluginsFolderCode,
            PluginListModuleCode,
            ModuleDefinitionModuleCode,
            UsersModuleCode,
            RolesModuleCode
        };

        private static readonly PlatformRootDefinition[] PlatformRoots =
        {
            new(DashboardModuleCode, "仪表盘", "/", "fluent:home-24-regular", IsSystem: true, Expanded: true, IsPage: true),
            new(SystemRootCode, "系统", string.Empty, "fluent:settings-24-regular", IsSystem: false, Expanded: true, IsPage: false),
            new(MasterDataRootCode, "基础数据", string.Empty, "fluent:database-24-regular", IsSystem: false, Expanded: false, IsPage: false),
            new(ReportsRootCode, "报表", string.Empty, "fluent:data-bar-vertical-24-regular", IsSystem: false, Expanded: false, IsPage: false),
            new(LogsRootCode, "日志", string.Empty, "fluent:document-text-24-regular", IsSystem: false, Expanded: false, IsPage: false)
        };

        public static MenuNode CreateSuperRoot() => new()
        {
            Code = SuperRootCode,
            Title = SuperRootTitle,
            DisplayName = string.Empty,
            Path = string.Empty,
            IconClass = "fluent:apps-24-regular",
            IsSystem = true,
            Expanded = true,
            Children = new List<MenuNode>()
        };

        public static bool IsSuperRoot(MenuNode? node) =>
            node != null && string.Equals(node.Code, SuperRootCode, StringComparison.Ordinal);

        public static bool IsProtected(MenuNode? node) =>
            node != null && (node.IsSystem || (!string.IsNullOrEmpty(node.Code) && ProtectedCodes.Contains(node.Code)));

        /// <summary>侧栏与配置树应渲染的一级节点（跳过隐式超级根）。</summary>
        public static IReadOnlyList<MenuNode> GetVisibleRoots(List<MenuNode> tree)
        {
            ArgumentNullException.ThrowIfNull(tree);
            if (tree.Count == 0) return Array.Empty<MenuNode>();
            Normalize(tree);
            return tree[0].Children;
        }

        /// <returns>是否改写了树（需写回存储）。</returns>
        public static bool Normalize(List<MenuNode> tree)
        {
            ArgumentNullException.ThrowIfNull(tree);

            var changed = false;
            var superRoot = tree.FirstOrDefault(IsSuperRoot);

            if (superRoot == null)
            {
                var orphans = tree.ToList();
                tree.Clear();
                superRoot = CreateSuperRoot();
                foreach (var orphan in orphans)
                    superRoot.Children.Add(orphan);

                tree.Add(superRoot);
                if (EnsurePlatformRoots(superRoot))
                    changed = true;
                NormalizePathsRecursive(superRoot, ref changed);
                return true;
            }

            if (!string.Equals(superRoot.Code, SuperRootCode, StringComparison.Ordinal))
            {
                superRoot.Code = SuperRootCode;
                changed = true;
            }

            if (!superRoot.IsSystem)
            {
                superRoot.IsSystem = true;
                changed = true;
            }

            if (!string.Equals(superRoot.Title, SuperRootTitle, StringComparison.Ordinal))
            {
                superRoot.Title = SuperRootTitle;
                changed = true;
            }

            superRoot.Path = string.Empty;

            var topLevelOrphans = tree.Where(n => !ReferenceEquals(n, superRoot)).ToList();
            if (topLevelOrphans.Count > 0)
            {
                foreach (var orphan in topLevelOrphans)
                {
                    tree.Remove(orphan);
                    superRoot.Children.Add(orphan);
                }

                changed = true;
            }

            if (tree.IndexOf(superRoot) != 0)
            {
                tree.Remove(superRoot);
                tree.Insert(0, superRoot);
                changed = true;
            }

            if (EnsurePlatformRoots(superRoot))
                changed = true;

            if (MigrateLegacyNodes(superRoot))
                changed = true;

            if (EnsureProtectedFlags(superRoot))
                changed = true;

            NormalizePathsRecursive(superRoot, ref changed);
            return changed;
        }

        /// <summary>
        /// 旧库升级：<c>sys.system.plugins</c> 以前是「系统插件」页面本身，现在是目录；
        /// 原地改成目录（清掉 Path），插件列表 / 插件日志由 Core.Menus 登记后合并进来。
        /// 已退役的 Code 直接删除。
        /// </summary>
        private static bool MigrateLegacyNodes(MenuNode root)
        {
            var changed = false;

            void Walk(MenuNode parent)
            {
                for (var i = parent.Children.Count - 1; i >= 0; i--)
                {
                    var n = parent.Children[i];
                    if (!string.IsNullOrEmpty(n.Code) && RetiredCodes.Contains(n.Code))
                    {
                        parent.Children.RemoveAt(i);
                        changed = true;
                        continue;
                    }

                    if (string.Equals(n.Code, PluginsFolderCode, StringComparison.Ordinal) && !string.IsNullOrEmpty(n.Path))
                    {
                        n.Path = string.Empty;
                        if (string.Equals(n.Title, "系统插件", StringComparison.Ordinal))
                            n.Title = "插件";
                        n.Expanded = true;
                        changed = true;
                    }

                    if (string.Equals(n.Code, TaxonomyModuleCode, StringComparison.Ordinal)
                        && string.Equals(n.Title, "分类法", StringComparison.Ordinal))
                    {
                        n.Title = "层级分类";
                        changed = true;
                    }

                    Walk(n);
                }
            }

            Walk(root);
            return changed;
        }

        /// <summary>
        /// 按 Code 补齐平台一级 Root / 仪表盘挂点；已存在的不覆盖（保留用户改过的 Title 等）。
        /// </summary>
        public static bool EnsurePlatformRoots(MenuNode superRoot)
        {
            ArgumentNullException.ThrowIfNull(superRoot);
            var byCode = IndexByCode(superRoot);
            var changed = false;

            foreach (var definition in PlatformRoots)
            {
                if (byCode.ContainsKey(definition.Code))
                    continue;

                var node = new MenuNode
                {
                    Code = definition.Code,
                    Title = definition.Title,
                    Path = definition.IsPage ? NormalizePath(definition.Path) : string.Empty,
                    IconClass = definition.IconClass,
                    IsSystem = definition.IsSystem,
                    Expanded = definition.Expanded,
                    Children = new List<MenuNode>()
                };
                superRoot.Children.Add(node);
                byCode[definition.Code] = node;
                changed = true;
            }

            return changed;
        }

        /// <summary>
        /// 将模块登记的默认侧栏项合并进树：插入尚不存在的 Code；已有节点只同步 Path（模块改路由后旧地址不会变成死链）。
        /// 标题等用户改过的显示字段不覆盖。
        /// 调用方应先按「总开关 AND 子开关」过滤；本方法不再二次判断开关。
        /// </summary>
        public static bool MergeRegistrations(List<MenuNode> tree, IEnumerable<MenuRegistration> registrations)
        {
            ArgumentNullException.ThrowIfNull(tree);
            ArgumentNullException.ThrowIfNull(registrations);

            Normalize(tree);
            var root = tree[0];
            var byCode = IndexByCode(root);
            var pending = registrations
                .Where(i => !string.IsNullOrWhiteSpace(i.Code))
                .GroupBy(i => i.Code.Trim(), StringComparer.Ordinal)
                .Select(g => g.First())
                .ToList();

            var changed = false;
            bool progress;
            do
            {
                progress = false;
                foreach (var item in pending
                             .OrderBy(i => string.IsNullOrEmpty(i.Path) ? 0 : 1)
                             .ThenBy(i => i.SortOrder)
                             .ThenBy(i => i.Code, StringComparer.Ordinal))
                {
                    var code = item.Code.Trim();
                    if (byCode.TryGetValue(code, out var existing))
                    {
                        var nextPath = NormalizePath(item.Path);
                        if (!string.IsNullOrEmpty(nextPath)
                            && !string.Equals(existing.Path, nextPath, StringComparison.OrdinalIgnoreCase))
                        {
                            existing.Path = nextPath;
                            changed = true;
                        }
                        continue;
                    }

                    MenuNode parent;
                    if (string.IsNullOrWhiteSpace(item.ParentCode) ||
                        string.Equals(item.ParentCode, SuperRootCode, StringComparison.Ordinal))
                    {
                        parent = root;
                    }
                    else if (!byCode.TryGetValue(item.ParentCode.Trim(), out parent!))
                    {
                        continue;
                    }

                    var node = ToNode(item);
                    InsertChild(parent, node, item.SortOrder);
                    byCode[code] = node;
                    changed = true;
                    progress = true;
                }
            } while (progress);

            if (changed)
                EnsureProtectedFlags(root);

            return changed;
        }

        public static MenuNode RequireSuperRoot(List<MenuNode> tree)
        {
            Normalize(tree);
            return tree[0];
        }

        public static bool CanDelete(MenuNode? node) =>
            node != null && !IsProtected(node);

        public static bool CanEditDisplayName(MenuNode? node) =>
            node != null && !IsSuperRoot(node);

        public static bool CanEditTitle(MenuNode? node) =>
            node != null && !IsProtected(node) && string.IsNullOrEmpty(node.Path);

        public static string NewFolderCode() => $"folder.{Guid.NewGuid():N}"[..14];

        public static string NormalizePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            var p = path.Trim();
            if (p == "/") return "/";
            if (!p.StartsWith('/')) p = "/" + p;
            return p;
        }

        private static MenuNode ToNode(MenuRegistration item) => new()
        {
            Code = item.Code.Trim(),
            Title = item.Title ?? string.Empty,
            Path = NormalizePath(item.Path),
            IconClass = string.IsNullOrWhiteSpace(item.IconClass)
                ? "fluent:folder-24-regular"
                : item.IconClass,
            PermissionCode = item.PermissionCode ?? string.Empty,
            IsSystem = item.IsSystem || ProtectedCodes.Contains(item.Code.Trim()),
            Expanded = item.Expanded,
            Children = new List<MenuNode>()
        };

        private static void InsertChild(MenuNode parent, MenuNode child, int sortOrder)
        {
            if (sortOrder < 0 || sortOrder >= parent.Children.Count)
            {
                parent.Children.Add(child);
                return;
            }

            parent.Children.Insert(Math.Clamp(sortOrder, 0, parent.Children.Count), child);
        }

        private static Dictionary<string, MenuNode> IndexByCode(MenuNode root)
        {
            var map = new Dictionary<string, MenuNode>(StringComparer.Ordinal);
            void Walk(MenuNode n)
            {
                if (!string.IsNullOrEmpty(n.Code))
                    map[n.Code] = n;
                foreach (var c in n.Children)
                    Walk(c);
            }

            Walk(root);
            return map;
        }

        private static bool EnsureProtectedFlags(MenuNode root)
        {
            var changed = false;
            void Walk(MenuNode n)
            {
                if (!string.IsNullOrEmpty(n.Code) && ProtectedCodes.Contains(n.Code) && !n.IsSystem)
                {
                    n.IsSystem = true;
                    changed = true;
                }

                if (string.Equals(n.Code, MenuBuilderModuleCode, StringComparison.Ordinal) &&
                    !string.Equals(n.PermissionCode, PermissionCodes.MenuManage, StringComparison.Ordinal))
                {
                    n.PermissionCode = PermissionCodes.MenuManage;
                    changed = true;
                }

                foreach (var c in n.Children)
                    Walk(c);
            }

            Walk(root);
            return changed;
        }

        private static void NormalizePathsRecursive(MenuNode node, ref bool changed)
        {
            if (!string.IsNullOrEmpty(node.Path))
            {
                var normalized = NormalizePath(node.Path);
                if (!string.Equals(node.Path, normalized, StringComparison.Ordinal))
                {
                    node.Path = normalized;
                    changed = true;
                }
            }

            foreach (var child in node.Children)
                NormalizePathsRecursive(child, ref changed);
        }

        private sealed record PlatformRootDefinition(
            string Code,
            string Title,
            string Path,
            string IconClass,
            bool IsSystem,
            bool Expanded,
            bool IsPage);
    }
}
