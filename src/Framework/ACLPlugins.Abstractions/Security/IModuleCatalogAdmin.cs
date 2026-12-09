using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 模块目录管理面：查询已持久化的 Module→Page/Api→Action 树，以及扫描同步。
    /// 由 Foundation 实现；业务插件（Users / Rbac / ModuleManager）只依赖本接口，禁止引用 Foundation 程序集。
    /// </summary>
    public interface IModuleCatalogAdmin
    {
        /// <summary>完整目录树（含管理元数据：Id、排序、启用状态等）。</summary>
        Task<IReadOnlyList<ModuleCatalogModuleDto>> GetTreeAsync();

        /// <summary>按 Id 取单个模块；不存在返回 null。</summary>
        Task<ModuleCatalogModuleDto?> GetByIdAsync(long moduleId);

        /// <summary>扫描全部已加载插件并全量同步到目录表。</summary>
        Task<ModuleCatalogSyncResultDto> ScanAndSyncAllAsync();

        /// <summary>重新扫描并同步指定模块。</summary>
        Task<ModuleCatalogSyncResultDto> SyncModuleAsync(long moduleId);
    }

    public sealed class ModuleCatalogModuleDto
    {
        public long Id { get; set; }
        public string ModuleCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Tags { get; set; }
        public string? Platform { get; set; }
        public bool IsBuiltIn { get; set; }
        public bool IsEnabled { get; set; }
        public int SortOrder { get; set; }
        public string? Description { get; set; }
        public List<ModuleCatalogPageDto> PageViews { get; set; } = new();
        public List<ModuleCatalogApiDto> Apis { get; set; } = new();
        public List<ModuleCatalogAiToolDto> AiTools { get; set; } = new();
    }

    /// <summary>模块下的 API 端点（SYS_MODULE_API）。</summary>
    public sealed class ModuleCatalogApiDto
    {
        public long Id { get; set; }
        public string ServiceName { get; set; } = string.Empty;
        public string MethodName { get; set; } = string.Empty;
        public string HttpMethod { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public string? Description { get; set; }
        /// <summary>Anonymous / LoginOnly / Permission。</summary>
        public string AuthMode { get; set; } = string.Empty;
        public string? PermissionCode { get; set; }
    }

    /// <summary>模块下的 AI 工具（SYS_MODULE_AI_TOOL）。</summary>
    public sealed class ModuleCatalogAiToolDto
    {
        public long Id { get; set; }
        public string ToolName { get; set; } = string.Empty;
        public string? ToolDescription { get; set; }
        public string? PromptTitle { get; set; }
        public bool ConfirmBeforeExecute { get; set; }
        public string HttpMethod { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public string PermissionCode { get; set; } = string.Empty;
    }

    public sealed class ModuleCatalogPageDto
    {
        public long Id { get; set; }
        public string ViewCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int SortOrder { get; set; }
        public string? Description { get; set; }
        /// <summary>Page 或 Api。</summary>
        public string ResourceKind { get; set; } = "Page";
        public List<ModuleCatalogButtonDto> Buttons { get; set; } = new();
    }

    public sealed class ModuleCatalogButtonDto
    {
        public long Id { get; set; }
        public string ButtonCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Icon { get; set; }
        public bool IsEnabled { get; set; }
        public int SortOrder { get; set; }
        public string? Description { get; set; }
    }

    public sealed class ModuleCatalogSyncResultDto
    {
        public int ModulesAdded { get; set; }
        public int ModulesUpdated { get; set; }
        public int ViewsAdded { get; set; }
        public int ViewsUpdated { get; set; }
        public int ViewsDeleted { get; set; }
        public int ButtonsAdded { get; set; }
        public int ButtonsUpdated { get; set; }
        public int ButtonsDeleted { get; set; }
        public int ApisAdded { get; set; }
        public int ApisUpdated { get; set; }
        public int ApisDeleted { get; set; }
        public int AiToolsAdded { get; set; }
        public int AiToolsUpdated { get; set; }
        public int AiToolsDeleted { get; set; }
    }
}
