using System.Collections.Generic;

namespace ACLPlugins.Security.Abstractions
{
    public class ScannedViewButtonInfo
    {
        public string ButtonCode { get; set; } = string.Empty;
        public string ButtonName { get; set; } = string.Empty;
        public string DisplayName { get => ButtonName; set => ButtonName = value; }
        public string Placement { get; set; } = string.Empty;
        public string CommandKey { get; set; } = string.Empty;
    }

    public class ScannedPageViewInfo
    {
        public string ViewCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string PageRoute { get; set; } = string.Empty;
        public List<ScannedViewButtonInfo> Buttons { get; set; } = new();
    }

    public class ScannedModuleInfo
    {
        public string ModuleCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string PluginName { get; set; } = string.Empty;
        public string ModuleType { get; set; } = string.Empty;
        public string TargetEntity { get; set; } = string.Empty;
        public List<ScannedPageViewInfo> PageViews { get; set; } = new();
    }

    /// <summary>
    /// 系统模块/视图/按钮自动扫描器抽象接口 (ISP/DIP 原则)
    /// </summary>
    public interface IModuleScanService
    {
        List<ScannedModuleInfo> ScanAll();
    }
}
