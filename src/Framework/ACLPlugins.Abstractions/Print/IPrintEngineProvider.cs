namespace ACLPlugins.Abstractions.Print
{
    /// <summary>
    /// 可插拔打印引擎提供者契约（如 Stimulsoft 报表、BarTender 标签等）。
    /// 每个打印引擎以独立插件注册自身到 DI，由核心打印模块统一发现与调度。
    /// </summary>
    public interface IPrintEngineProvider
    {
        /// <summary>引擎唯一标识，如 "Stimulsoft"、"BarTender"。</summary>
        string Key { get; }

        /// <summary>界面展示名称（中文 msgid，由上层走 PO 翻译）。</summary>
        string Label { get; }

        /// <summary>下拉选项排序值，越小越靠前。</summary>
        int Order { get; }

        /// <summary>模板文件扩展名（含点号），如 ".mrt"、".btw"。</summary>
        string FileExtension { get; }

        /// <summary>是否支持浏览器端在线设计模板。</summary>
        bool SupportsWebDesign => !string.IsNullOrWhiteSpace(DesignerComponentUrl);

        /// <summary>是否支持浏览器端在线预览模板。</summary>
        bool SupportsWebPreview => !string.IsNullOrWhiteSpace(ViewerComponentUrl);

        /// <summary>是否支持通过上传/下载管理模板文件（如 .btw、.mrt）。</summary>
        bool SupportsFileUpload => true;

        /// <summary>是否支持服务端打印执行（如 BarTender Integration / Print Portal）。</summary>
        bool SupportsServerPrint => false;

        /// <summary>在线设计器 Vue 组件静态路径（不支持在线设计时为 null）。</summary>
        string? DesignerComponentUrl => null;

        /// <summary>在线预览器 Vue 组件静态路径（不支持在线预览时为 null）。</summary>
        string? ViewerComponentUrl => null;

        /// <summary>返回前端引擎运行时所需的配置项（不含敏感凭据）。</summary>
        IReadOnlyDictionary<string, object?> GetClientOptions(IServiceProvider services)
            => EmptyOptions;

        private static readonly IReadOnlyDictionary<string, object?> EmptyOptions =
            new Dictionary<string, object?>(StringComparer.Ordinal);
    }
}
