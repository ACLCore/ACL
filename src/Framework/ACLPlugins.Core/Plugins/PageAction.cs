using System.Reflection;
using ACLPlugins.Commands;
using ACLPlugins.Security;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 声明页面中的一个可控操作（按钮、菜单项等）。
    /// 实体页面的操作由 ConfigureToolbar 自动发现。
    /// 自定义页面（Vue/React/Blazor）需要通过 AppResource.CustomActions 手动声明。
    /// </summary>
    public class PageAction
    {
        /// <summary>操作标识符，如 "export"、"refresh"、"sync"</summary>
        public string Key { get; set; } = "";

        /// <summary>操作显示名称，如 "导出报表"</summary>
        public string Label { get; set; } = "";

        /// <summary>图标 CSS 类名</summary>
        public string? Icon { get; set; }

        public Type? HandlerType { get; internal set; }

        public PageAction() { }

        public PageAction(string key, string label, string? icon = null)
        {
            Key = key;
            Label = label;
            Icon = icon;
        }
    }
    /// <summary>与元数据工具栏一致的命令添加入口。</summary>
    public static class PageActionExtensions
    {
        /// <summary>从 Handler 的 Command 特性读取动作键、名称与图标；不负责服务注册。</summary>
        public static PageAction AddCommand<THandler>(this ICollection<PageAction> actions) where THandler : class, ICommandHandler
        {
            ArgumentNullException.ThrowIfNull(actions);
            var type = typeof(THandler);
            var command = type.GetCustomAttribute<CommandAttribute>();
            if (type.IsAbstract || type.ContainsGenericParameters || command == null
                || command.AllowAnonymous || typeof(ICommandAuthorization).IsAssignableFrom(type)
                || typeof(ICommandPermissionSource).IsAssignableFrom(type)
                || string.IsNullOrWhiteSpace(command.Label)
                || command.PermissionCode?.StartsWith(PermissionCodes.Prefix, StringComparison.Ordinal) != true
                || !PermissionCodes.TryParse(command.PermissionCode, out _, out _, out var key))
                throw new InvalidOperationException($"页面命令 {type.FullName} 必须在 Command 特性声明名称和有效的 CMD 页面权限。");

            var action = new PageAction(key, command.Label, command.Icon) { HandlerType = type };
            actions.Add(action);
            return action;
        }

    }
}
