using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.DependencyInjection;
using ACLPlugins.Core;
using ACLPlugins.Abstractions;

namespace ACLPlugins.Runtime.Services
{
    public enum PluginState
    {
        Active,
        Failed,
        /// <summary>管理员停用：程序集不加载、不注册服务/路由/后台任务，重启后仍停用。</summary>
        Disabled
    }

    public class PluginApiEndpoint
    {
        public string HttpMethod { get; set; } = "GET";
        public string Route { get; set; } = "";
        public string ActionName { get; set; } = "";
        public string ControllerOrService { get; set; } = "";
        public string Description { get; set; } = "";
    }

    /// <summary>
    /// 插件运行时上下文模型
    /// </summary>
    public class PluginInfo
    {
        public string Id { get; set; } = string.Empty;

        /// <summary>
        /// 插件声明式元数据 (唯一标准元数据契约)
        /// </summary>
        public ManifestAttribute Manifest { get; set; } = new();

        /// <summary>
        /// 插件启动与生命周期实例 (统一使用 IModuleStartup)
        /// </summary>
        public IModuleStartup? Startup { get; set; }

        public CollectibleAssemblyLoadContext? LoadContext { get; set; }
        public DateTime LoadedAt { get; set; }
        public string AssemblyPath { get; set; } = string.Empty;

        /// <summary>DLL 文件版本（资源管理器「详细信息 → 文件版本」），如 1.0.0.235。</summary>
        public string FileVersion { get; set; } = string.Empty;

        /// <summary>DLL 产品版本，通常带 commit 后缀，如 1.0.0.235+b5353b220f。</summary>
        public string ProductVersion { get; set; } = string.Empty;

        /// <summary>插件 DLL 的 SHA-256（十六进制）。版本号没改但文件换了，靠它看出来。</summary>
        public string FileHash { get; set; } = string.Empty;

        /// <summary>程序集 MVID，每次编译都不同。</summary>
        public string ModuleVersionId { get; set; } = string.Empty;

        /// <summary>加载本插件的 Shell 代号（内部用，页面上不展示）。</summary>
        public int Generation { get; set; }

        /// <summary>核心插件，不允许停用（热替换照常）。见 <see cref="ManifestAttribute.IsCore"/>。</summary>
        public bool IsCore => Manifest.IsCore;

        /// <summary>对外展示的版本：优先文件版本，没有再退回 Manifest.Version。</summary>
        public string DisplayVersion => !string.IsNullOrWhiteSpace(FileVersion) ? FileVersion : Manifest.Version;

        public string ShortHash => FileHash.Length > 8 ? FileHash[..8] : FileHash;
        public bool IsEnabled { get; set; } = true;
        public PluginState State { get; set; } = PluginState.Active;
        public System.Reflection.Assembly? PluginAssembly { get; set; }
        public IServiceProvider? ServiceProvider { get; set; }
        public PluginStartupOptions StartupOptions { get; set; } = new();

        public ServiceProvider? RawPluginServiceProvider { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public class PluginHistoryInfo
    {
        public string PluginName { get; set; } = "";
        public string Version { get; set; } = "";
        public string FileHash { get; set; } = "";
        public string DirectoryPath { get; set; } = "";
        public DateTime ArchivedAt { get; set; }
    }
}
