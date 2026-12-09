using System;
using System.Collections.Generic;
using System.Linq;
using ACL.SharedEntities;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 把角色已授予的权限码收成扁平父子行，交给列表的 TreeGrid（与组织、分类同一套）。
    /// 分组行用负数 Id，不入库。名称取权限目录；目录没有的码仍按编码分段挂出来。
    /// </summary>
    public static class GrantedPermissionTreeRows
    {
        public const string UnknownModuleTitle = "未登记权限";

        public static List<SysPermGrant> Build(
            long roleId,
            IReadOnlyList<SysPermGrant> grants,
            IReadOnlyList<PermissionCatalogNode>? catalog)
        {
            var remaining = grants
                .Where(g => g != null && !string.IsNullOrWhiteSpace(g.PermissionCode))
                .ToList();
            var modules = new List<ModuleBucket>();
            var moduleMap = new Dictionary<string, ModuleBucket>(StringComparer.Ordinal);

            if (catalog != null)
            {
                foreach (var module in catalog)
                    Collect(module, null, null, remaining, modules, moduleMap);
            }

            foreach (var grant in remaining.ToList())
            {
                var moduleTitle = string.IsNullOrEmpty(grant.ModuleTitle) ? UnknownModuleTitle : grant.ModuleTitle;
                var moduleCode = string.IsNullOrEmpty(grant.ModuleTitle) ? string.Empty : grant.ModuleTitle;
                var module = GetModule(modules, moduleMap, "raw:" + moduleTitle, moduleTitle, moduleCode);
                var resourceTitle = grant.ResourceTitle ?? string.Empty;
                var resource = GetResource(
                    module,
                    string.IsNullOrEmpty(resourceTitle) ? "" : "raw:" + resourceTitle,
                    resourceTitle,
                    string.IsNullOrEmpty(resourceTitle) ? string.Empty : "页面",
                    resourceTitle);
                var actionTitle = string.IsNullOrEmpty(grant.ActionTitle) ? grant.PermissionCode : grant.ActionTitle;
                resource.Actions.Add((grant, actionTitle));
            }

            return Emit(roleId, modules);
        }

        private static void Collect(
            PermissionCatalogNode node,
            PermissionCatalogNode? module,
            PermissionCatalogNode? resource,
            List<SysPermGrant> remaining,
            List<ModuleBucket> modules,
            Dictionary<string, ModuleBucket> moduleMap)
        {
            if (IsAction(node))
            {
                if (module == null || string.IsNullOrWhiteSpace(node.Code)) return;
                var taken = Take(remaining, node.Code);
                if (taken.Count == 0) return;
                var bucket = GetModule(modules, moduleMap, KeyOf(module), TitleOf(module), CodeOf(module));
                var place = resource == null
                    ? GetResource(bucket, "", "", "", "")
                    : GetResource(bucket, KeyOf(resource), TitleOf(resource), KindOf(resource.Type), CodeOf(resource));
                foreach (var grant in taken)
                    place.Actions.Add((grant, TitleOf(node)));
                return;
            }

            if (IsResource(node))
            {
                foreach (var child in node.Children)
                    Collect(child, module, node, remaining, modules, moduleMap);
                return;
            }

            foreach (var child in node.Children)
                Collect(child, node, null, remaining, modules, moduleMap);
        }

        private static List<SysPermGrant> Emit(long roleId, List<ModuleBucket> modules)
        {
            var rows = new List<SysPermGrant>();
            var seq = 0L;
            foreach (var module in modules)
            {
                if (module.Resources.All(r => r.Actions.Count == 0)) continue;
                var moduleRow = Group(roleId, ref seq, 0, module.Title, module.Code, "模块");
                rows.Add(moduleRow);
                foreach (var resource in module.Resources)
                {
                    if (resource.Actions.Count == 0) continue;
                    var parentId = moduleRow.Id;
                    if (!string.IsNullOrEmpty(resource.Title))
                    {
                        var resourceRow = Group(roleId, ref seq, moduleRow.Id, resource.Title, resource.Code, resource.Kind);
                        rows.Add(resourceRow);
                        parentId = resourceRow.Id;
                    }

                    foreach (var (grant, actionTitle) in resource.Actions)
                    {
                        grant.TreeParentIdValue = parentId;
                        grant.TitleText = actionTitle;
                        grant.KindText = "操作";
                        rows.Add(grant);
                    }
                }
            }

            return rows;
        }

        private static SysPermGrant Group(long roleId, ref long seq, long parentId, string title, string code, string kind)
        {
            return new SysPermGrant
            {
                Id = --seq,
                RoleId = roleId,
                PermissionCode = code ?? string.Empty,
                TreeParentIdValue = parentId,
                TitleText = title,
                KindText = kind
            };
        }

        private static List<SysPermGrant> Take(List<SysPermGrant> remaining, string code)
        {
            var hits = remaining
                .Where(g => string.Equals(g.PermissionCode, code, StringComparison.Ordinal))
                .ToList();
            foreach (var hit in hits)
                remaining.Remove(hit);
            return hits;
        }

        private static ModuleBucket GetModule(
            List<ModuleBucket> modules,
            Dictionary<string, ModuleBucket> moduleMap,
            string key,
            string title,
            string code)
        {
            if (moduleMap.TryGetValue(key, out var found)) return found;
            var created = new ModuleBucket { Title = title, Code = code };
            moduleMap[key] = created;
            modules.Add(created);
            return created;
        }

        private static ResourceBucket GetResource(ModuleBucket module, string key, string title, string kind, string code)
        {
            var found = module.Resources.FirstOrDefault(r => r.Key == key);
            if (found != null) return found;
            var created = new ResourceBucket { Key = key, Title = title, Kind = kind, Code = code };
            module.Resources.Add(created);
            return created;
        }

        private static bool IsAction(PermissionCatalogNode node)
            => node.Type == "Action";

        private static bool IsResource(PermissionCatalogNode node)
            => node.Type is "Page" or "Part" or "Api" or "Ai";

        private static string KeyOf(PermissionCatalogNode node)
            => !string.IsNullOrWhiteSpace(node.Key) ? node.Key
                : !string.IsNullOrWhiteSpace(node.Code) ? node.Code
                : node.Title ?? string.Empty;

        private static string TitleOf(PermissionCatalogNode node)
            => string.IsNullOrWhiteSpace(node.Title) ? node.Code ?? string.Empty : node.Title;

        private static string CodeOf(PermissionCatalogNode node)
            => string.IsNullOrWhiteSpace(node.Code) ? node.Title ?? string.Empty : node.Code;

        private static string KindOf(string? type) => type switch
        {
            "Page" => "菜单",
            "Part" => "页签",
            "Api" => "API",
            "Ai" => "AI",
            _ => "页面"
        };

        private sealed class ModuleBucket
        {
            public string Title { get; set; } = string.Empty;
            public string Code { get; set; } = string.Empty;
            public List<ResourceBucket> Resources { get; } = new();
        }

        private sealed class ResourceBucket
        {
            public string Key { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public string Code { get; set; } = string.Empty;
            public string Kind { get; set; } = string.Empty;
            public List<(SysPermGrant Grant, string ActionTitle)> Actions { get; } = new();
        }
    }
}
