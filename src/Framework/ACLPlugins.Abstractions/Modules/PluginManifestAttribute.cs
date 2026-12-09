using System;
using System.Reflection;

namespace ACLPlugins.Abstractions
{
    /// <summary>
    /// 声明式模块清单特性。
    /// 标注在 Assembly 上或 ModuleStartup 派生类上。
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public class ManifestAttribute : Attribute
    {
        /// <summary>
        /// 模块唯一标识符 (例如 "SupplierManager")
        /// </summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>
        /// 模块显示名称 (例如 "供应商管理")
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// 模块功能描述
        /// </summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// 语义化版本号 (例如 "1.0.0")
        /// </summary>
        public string Version { get; set; } = "1.0.0";

        /// <summary>
        /// 作者或维护团队
        /// </summary>
        public string Author { get; set; } = "System";

        /// <summary>
        /// 业务分类
        /// </summary>
        public string Category { get; set; } = "Default";

        /// <summary>
        /// 模块业务标签清单 (例如 ["QMS", "化学检验", "实验室"])
        /// </summary>
        public string[] Tags { get; set; } = Array.Empty<string>();

        /// <summary>
        /// 依赖的前置模块清单 (例如 ["Core.Foundation"])
        /// </summary>
        public string[] Dependencies { get; set; } = Array.Empty<string>();

        /// <summary>
        /// 启动优先级（数字越小越优先执行，默认 0）
        /// </summary>
        public int Order { get; set; } = 0;

        /// <summary>
        /// 核心插件：宿主离了它跑不起来（用户、菜单、权限、基础支撑）。
        /// 管理页不允许停用（上传新版本热替换不受限）。
        /// </summary>
        public bool IsCore { get; set; }

        public ManifestAttribute() { }

        public ManifestAttribute(string name)
        {
            Name = name;
        }

        public ManifestAttribute(string id, string name)
        {
            Id = id;
            Name = name;
        }

        /// <summary>
        /// 从程序集或启动类中精准提取 Manifest 元数据（若未声明则自动基于 Assembly 推导默认值）
        /// </summary>
        public static ManifestAttribute Extract(Assembly? assembly, Type? startupType = null)
        {
            var attr = startupType?.GetCustomAttribute<ManifestAttribute>()
                       ?? assembly?.GetCustomAttribute<ManifestAttribute>();

            if (attr != null)
            {
                if (string.IsNullOrEmpty(attr.Id)) attr.Id = startupType?.Name ?? assembly?.GetName().Name ?? "Unknown";
                if (string.IsNullOrEmpty(attr.Name)) attr.Name = attr.Id;
                if (string.IsNullOrEmpty(attr.Version) && assembly != null)
                    attr.Version = assembly.GetName().Version?.ToString(3) ?? "1.0.0";
                return attr;
            }

            var fallbackId = startupType?.Name ?? assembly?.GetName().Name ?? "Plugin";
            var fallbackVer = assembly?.GetName().Version?.ToString(3) ?? "1.0.0";
            return new ManifestAttribute
            {
                Id = fallbackId,
                Name = fallbackId,
                Version = fallbackVer,
                Description = $"{fallbackId} 模块"
            };
        }
    }
}
