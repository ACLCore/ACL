using System.Reflection;
using ACLPlugins.Commands;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Security
{
    /// <summary>
    /// 自定义页按钮是否显示。键来自 <see cref="ACLPlugins.Core.AppResource.CustomActions"/>，
    /// 权限码与模块扫描相同：<c>CMD.{模块}.{资源}.{Key}</c>。
    /// 逐项使用统一权限检查，模块停用和会话有效性检查对管理员同样生效。实体工具栏「有新增就能看见保存」的捷径不在这里。
    /// </summary>
    public static class PageActionAccess
    {
        /// <summary>页面入口始终存在；调用方不需要为没有按钮的页面重复声明 View。</summary>
        public static IEnumerable<PageAction> GetActions(AppResource resource)
        {
            var actions = resource.CustomActions ?? new List<PageAction>();
            if (!actions.Any(action => action.Key == "View"))
                yield return new PageAction("View", "进入页面");
            foreach (var action in actions) yield return action;
        }

        public static IReadOnlyDictionary<string, PageActionCommand> GetCommands(AppResource resource)
            => GetActions(resource).Where(action => action.HandlerType != null).ToDictionary(
                action => action.Key,
                action => new PageActionCommand(action.HandlerType!.FullName!,
                    ACLPlugins.Commands.CommandHandlerMetadata.RequiresBlazorCircuit(action.HandlerType), action.Label, action.Icon),
                System.StringComparer.Ordinal);

        public static string GetPermissionCode(string? module, AppResource resource, PageAction action)
        {
            var expected = PermissionCodes.ForAction(module, resource.Code, action.Key);
            if (action.HandlerType == null) return expected;
            var permission = action.HandlerType.GetCustomAttribute<CommandAttribute>()?.PermissionCode;
            if (!string.Equals(permission, expected, System.StringComparison.Ordinal))
                throw new InvalidOperationException($"页面动作 {resource.Code}.{action.Key} 与处理器 {action.HandlerType.FullName} 的权限不一致：期望 {expected}，实际 {permission}。");
            return permission;
        }

        public static async Task<IReadOnlyList<string>> GrantedKeysAsync(
            ICurrentUserService? user,
            string? module,
            ACLPlugins.Core.AppResource? resource)
        {
            if (resource == null || user == null) return System.Array.Empty<string>();
            var visible = new List<string>();
            foreach (var action in GetActions(resource))
            {
                if (string.IsNullOrWhiteSpace(action.Key) || visible.Contains(action.Key)) continue;
                var code = GetPermissionCode(module, resource, action);
                if (await user.HasPermissionAsync(code))
                    visible.Add(action.Key);
            }
            return visible;
        }
    }
}

namespace ACLPlugins.Core.Security
{
    public sealed record PageActionCommand(string Command, bool RequiresBlazorCircuit, string Label, string? Icon);
}
