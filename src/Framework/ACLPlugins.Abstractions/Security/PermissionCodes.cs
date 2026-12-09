using System;
using System.Collections.Generic;
using System.Reflection;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 权限编码：模块 → 资源（页面或 API）→ 动作。
    /// 格式 <c>CMD.{Module}.{Resource}.{Action}</c>；Module 可含点号（如 Core.Rbac）。
    /// </summary>
    public static class PermissionCodes
    {
        public const string Prefix = "CMD.";

        /// <summary>专供模型调用的 AI 工具。格式 <c>AI.{Module}.{Resource}.{Action}</c>。</summary>
        public const string AiPrefix = "AI.";

        /// <summary>未手写 Permission 的独立 HTTP 接口。格式 <c>API.{Module}.{Resource}.{Action}</c>。</summary>
        public const string ApiPrefix = "API.";
        public const string LookupPrefix = "LOOKUP.";

        public static string ForLookup(string? module, string resource, string code = "Select")
            => Compose(LookupPrefix, module, resource, code);

        public const string ModuleRuntime = "Runtime";
        public const string ModuleRbac = "Core.Rbac";
        public const string ModuleUsers = "Core.Users";
        public const string ModuleFoundation = "Core.Foundation";
        public const string ModuleManager = "ModuleManager";
        public const string ModuleMenus = "Core.Menus";
        public const string ModuleSupplier = "SupplierManager";
        public const string ModuleWorkflows = "Workflows";
        public const string ModuleAiAssistant = "AiAssistant";

        public const string RoleGrant = "CMD.Core.Rbac.SysRole.GrantPermissions";
        public const string RoleView = "CMD.Core.Rbac.SysRole.View";
        public const string UserGroupView = "CMD.Core.Rbac.SysUserGroup.View";

        /// <summary>管理员在组成员页签设/撤组主。</summary>
        public const string GroupMemberSetOwner = "CMD.Core.Rbac.SysUserGroupMember.SetOwner";

        public const string OrgView = "CMD.Core.Rbac.SysOrg.View";
        public const string RbacAuditView = "CMD.Core.Rbac.SysRbacAuditLog.View";
        public const string UserView = "CMD.Core.Users.SysUser.View";
        public const string UserSave = "CMD.Core.Users.SysUser.Save";
        public const string UserResetPassword = "CMD.Core.Users.SysUser.ResetPassword";
        public const string UserUnlock = "CMD.Core.Users.SysUser.Unlock";
        public const string LoginLogView = "CMD.Core.Users.SysLoginLog.View";
        public const string UserViewEffectiveAccess = "CMD.Core.Users.SysUser.ViewEffectiveAccess";
        public const string ModuleView = "CMD.ModuleManager.SysModule.View";
        public const string ModuleScan = "CMD.ModuleManager.SysModule.ScanModules";
        public const string MenuView = "CMD.Core.Menus.MenuBuilder.View";
        public const string MenuManage = "CMD.Core.Menus.MenuBuilder.Manage";
        public const string WorkflowDesignerManage = "CMD.Workflows.WorkflowDesigner.Manage";
        public const string WorkflowDesignerSave = "CMD.Workflows.WorkflowDesigner.Save";
        public const string WorkflowDesignerOnline = "CMD.Workflows.WorkflowDesigner.Online";
        public const string WorkflowDesignerOffline = "CMD.Workflows.WorkflowDesigner.Offline";
        public const string WorkflowDefinitionSave = "CMD.Workflows.WorkflowDefinition.Save";
        public const string WorkflowDefinitionView = "CMD.Workflows.WorkflowDefinition.View";
        public const string WorkflowInstanceView = "CMD.Workflows.WorkflowInstance.View";
        public const string NotificationChannelsManage = "CMD.Notifications.ChannelSettings.Manage";
        // 模型定义页的读接口权限；写动作由 ContentTypesPage 的处理器关联统一生成。
        public const string ContentDefinitionView = "CMD.Core.Foundation.ContentTypes.View";
        public const string ContentItemView = "CMD.Core.Foundation.ContentItems.View";
        public const string ContentItemAdd = "CMD.Core.Foundation.ContentItems.Add";
        public const string ContentItemSave = "CMD.Core.Foundation.ContentItems.Save";
        public const string ContentItemDelete = "CMD.Core.Foundation.ContentItems.Delete";
        public const string CodeRuleView = "CMD.Core.Foundation.CodeRule.View";
        public const string SiteSettingsView = "CMD.Core.Foundation.SiteSettings.View";
        public const string SiteSettingsManage = "CMD.Core.Foundation.SiteSettings.Manage";
        public const string InboxView = "CMD.Notifications.Inbox.View";
        public const string InboxSend = "CMD.Notifications.Inbox.Send";
        public const string ApiChatView = "API.AiAssistant.Chat.View";
        public const string ApiChatSave = "API.AiAssistant.Chat.Save";
        public const string ApiChatSelectProvider = "API.AiAssistant.Chat.SelectProvider";
        public const string AiMaterialItemQuery = "AI.Material.Item.Query";
        public const string AiWeatherQuery = "AI.AiAssistant.Weather.Query";
        public const string AiWorkflowListActivities = "AI.Workflows.WorkflowDefinition.ListActivities";
        public const string AiWorkflowGetDefinition = "AI.Workflows.WorkflowDefinition.GetDefinition";
        public const string AiWorkflowListDefinitions = "AI.Workflows.WorkflowDefinition.ListDefinitions";
        public const string AiWorkflowValidate = "AI.Workflows.WorkflowDefinition.Validate";
        public const string AiWorkflowSaveDraft = "AI.Workflows.WorkflowDefinition.SaveDraft";
        public const string AiWorkflowGetInstance = "AI.Workflows.WorkflowInstance.GetInstance";
        public const string AiWorkflowGetInstanceErrors = "AI.Workflows.WorkflowInstance.GetInstanceErrors";

        public static readonly string[] CrudVerbs = { "View", "Add", "Save", "Delete", "Export", "Import" };

        public static string ModuleFromAssembly(Assembly? assembly)
            => NormalizeModule(assembly?.GetName().Name);

        public static string NormalizeModule(string? pluginId)
        {
            if (string.IsNullOrWhiteSpace(pluginId)) return string.Empty;
            var name = pluginId.Trim();
            const string prefix = "ACLPlugins.";
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                name = name[prefix.Length..];
            }
            return name;
        }

        /// <summary>
        /// 生成 <c>CMD.{Module}.{Resource}.{Action}</c>。
        /// </summary>
        public static string ForAction(string? module, string resource, string action)
            => Compose(Prefix, module, resource, action);

        /// <summary>
        /// 生成 <c>AI.{Module}.{Resource}.{Action}</c>。[AiTool] 用这个，不要用 <see cref="ForAction"/>。普通 ApiFunction 用 <see cref="ForApi"/>。
        /// </summary>
        public static string ForAi(string? module, string resource, string action)
            => Compose(AiPrefix, module, resource, action);

        /// <summary>
        /// 生成 <c>API.{Module}.{Resource}.{Action}</c>。独立 HTTP 接口未手写 Permission 时用这个。
        /// </summary>
        public static string ForApi(string? module, string resource, string action)
            => Compose(ApiPrefix, module, resource, action);

        private static string Compose(string prefix, string? module, string resource, string action)
        {
            var m = string.IsNullOrWhiteSpace(module) ? ModuleRuntime : module.Trim();
            var r = (resource ?? string.Empty).Trim();
            var a = (action ?? string.Empty).Trim();
            if (r.Length == 0 || a.Length == 0)
            {
                return string.Empty;
            }

            return $"{prefix}{m}.{r}.{a}";
        }

        public static string ForStandaloneApi(string? pluginId, string serviceName, string methodName)
            => ForApi(NormalizeModule(pluginId), serviceName, methodName);

        /// <summary>
        /// 解析 <c>CMD.</c> 或 <c>AI.</c> 开头的权限码：最后一段动作，倒数第二段资源，其余为模块。
        /// </summary>
        public static bool TryParse(string? permissionCode, out string module, out string resource, out string action)
        {
            module = string.Empty;
            resource = string.Empty;
            action = string.Empty;
            if (!TryStripPrefix(permissionCode, out var rest)) return false;
            var lastDot = rest.LastIndexOf('.');
            if (lastDot <= 0 || lastDot >= rest.Length - 1) return false;

            action = rest[(lastDot + 1)..];
            var head = rest[..lastDot];
            var resourceDot = head.LastIndexOf('.');
            if (resourceDot <= 0 || resourceDot >= head.Length - 1) return false;

            module = head[..resourceDot];
            resource = head[(resourceDot + 1)..];
            return module.Length > 0 && resource.Length > 0 && action.Length > 0;
        }

        public static bool GrantedContains(ISet<string> granted, string? code)
        {
            if (granted == null || string.IsNullOrWhiteSpace(code)) return false;
            if (granted.Contains("*")) return true;
            return granted.Contains(code.Trim());
        }

        public static bool IsActionVisible(string? permissionCode, ISet<string> granted)
        {
            if (granted == null) return false;
            if (granted.Contains("*")) return true;
            foreach (var code in VisibilityCodes(permissionCode))
                if (GrantedContains(granted, code)) return true;
            return false;
        }

        /// <summary>持有其中任一权限码即可看到该动作。</summary>
        public static IReadOnlyList<string> VisibilityCodes(string? permissionCode)
        {
            var code = permissionCode?.Trim() ?? string.Empty;
            if (code.Length == 0) return Array.Empty<string>();

            // 工具栏「保存」快捷只适用于 CMD. 页面动作。AI.Chat.Save 等助手码必须单独持有。
            if (code.StartsWith(Prefix, StringComparison.Ordinal)
                && TryParse(code, out var module, out var resource, out var action)
                && string.Equals(action, "Save", StringComparison.Ordinal))
                return new[] { code, ForAction(module, resource, "Add"), ForAction(module, resource, "Delete") };

            return new[] { code };
        }

        /// <summary>
        /// 角色授权只记录直接选择。包含关系由 IPermissionImplications 在读取时展开。
        /// 取消 View 只清同一前缀下的同模块同资源。
        /// </summary>
        public static void Toggle(ISet<string> selected, string code, bool isChecked)
        {
            if (string.IsNullOrWhiteSpace(code)) return;
            code = code.Trim();

            if (!TryParse(code, out var module, out var resource, out var action))
            {
                if (isChecked) selected.Add(code);
                else selected.Remove(code);
                return;
            }

            if (string.Equals(action, "View", StringComparison.Ordinal) && !isChecked)
            {
                var toRemove = new List<string>();
                foreach (var existing in selected)
                {
                    if (!SameFamily(code, existing)) continue;
                    if (TryParse(existing, out var m, out var r, out _)
                        && string.Equals(m, module, StringComparison.Ordinal)
                        && string.Equals(r, resource, StringComparison.Ordinal))
                    {
                        toRemove.Add(existing);
                    }
                }

                foreach (var item in toRemove)
                {
                    selected.Remove(item);
                }

                return;
            }

            if (isChecked)
            {
                selected.Add(code);
            }
            else
            {
                selected.Remove(code);
            }
        }

        /// <summary>
        /// 授予页面子动作时补上同资源的 View。AI 只在动作本身是 Save 等页面动词时补 View。
        /// ListActivities、SaveDraft、GetInstance 这类工具动作不补父级。
        /// </summary>
        public static List<string> EnsureParentViews(IEnumerable<string> codes)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var code in codes)
            {
                if (string.IsNullOrWhiteSpace(code)) continue;
                var trimmed = code.Trim();
                set.Add(trimmed);
                if (TryParse(trimmed, out var module, out var resource, out var action)
                    && ShouldAddParentView(trimmed, action))
                {
                    set.Add(ParentView(trimmed, module, resource));
                }
            }

            return new List<string>(set);
        }

        public static bool TryGetParentView(string code, out string parent)
        {
            parent = string.Empty;
            if (!TryParse(code, out var module, out var resource, out var action) || !ShouldAddParentView(code, action)) return false;
            parent = ParentView(code, module, resource);
            return true;
        }

        private static bool ShouldAddParentView(string code, string action)
        {
            if (string.Equals(action, "View", StringComparison.Ordinal)) return false;
            if (code.StartsWith(Prefix, StringComparison.Ordinal)) return true;
            return code.StartsWith(AiPrefix, StringComparison.Ordinal) && IsCrudVerb(action);
        }

        private static bool SameFamily(string left, string right)
        {
            var prefix = PrefixOf(left);
            return prefix.Length > 0 && right.StartsWith(prefix, StringComparison.Ordinal);
        }

        private static string PrefixOf(string code)
        {
            if (code.StartsWith(AiPrefix, StringComparison.Ordinal)) return AiPrefix;
            if (code.StartsWith(ApiPrefix, StringComparison.Ordinal)) return ApiPrefix;
            if (code.StartsWith(LookupPrefix, StringComparison.Ordinal)) return LookupPrefix;
            if (code.StartsWith(Prefix, StringComparison.Ordinal)) return Prefix;
            return string.Empty;
        }

        private static bool TryStripPrefix(string? permissionCode, out string rest)
        {
            rest = string.Empty;
            if (string.IsNullOrWhiteSpace(permissionCode)) return false;
            var code = permissionCode.Trim();
            var prefix = PrefixOf(code);
            if (prefix.Length == 0) return false;
            rest = code[prefix.Length..];
            return true;
        }

        private static string ParentView(string code, string module, string resource)
        {
            if (code.StartsWith(AiPrefix, StringComparison.Ordinal))
                return ForAi(module, resource, "View");
            if (code.StartsWith(ApiPrefix, StringComparison.Ordinal))
                return ForApi(module, resource, "View");
            return ForAction(module, resource, "View");
        }

        public static bool IsCrudVerb(string? verb)
        {
            if (string.IsNullOrEmpty(verb)) return false;
            foreach (var crud in CrudVerbs)
            {
                if (string.Equals(crud, verb, StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }
}
