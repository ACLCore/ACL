using System;
using System.Reflection;
using ACLPlugins.Security;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 侧栏页面地址。登记方只写 <c>/view/页面</c>，合并时按插件程序集补上模块段。
    /// 已经带模块、或不是 <c>/view/</c> 的地址保持原样。
    /// </summary>
    public static class ViewMenuPaths
    {
        public static string Qualify(string? module, string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            var normalized = path.Trim();
            if (!normalized.StartsWith('/')) normalized = "/" + normalized;

            const string prefix = "/view/";
            if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return normalized;

            var rest = normalized[prefix.Length..];
            if (rest.Length == 0 || rest.Contains('/'))
                return normalized;
            if (string.IsNullOrWhiteSpace(module))
                return normalized;

            return prefix + module.Trim() + "/" + rest;
        }

        public static string QualifyFromAssembly(Assembly? assembly, string? path)
            => Qualify(PermissionCodes.ModuleFromAssembly(assembly), path);
    }
}
