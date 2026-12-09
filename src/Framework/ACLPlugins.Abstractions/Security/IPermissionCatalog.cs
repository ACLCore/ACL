using System.Collections.Generic;
using System.Threading.Tasks;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 权限目录节点。树形：模块 → 资源（菜单 PageView 或独立 API）→ 动作。
    /// 工具栏 Command 与按钮是同一动作，不会作为第三类资源出现。
    /// </summary>
    public sealed class PermissionCatalogNode
    {
        public string Key { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        /// <summary>Module | Page | Part | Api | Ai | Lookup | Action</summary>
        public string Type { get; set; } = string.Empty;
        /// <summary>副标题：API 动作用 HTTP 方法 + 路径，如 GET /api/CodeRule/options。</summary>
        public string? Description { get; set; }
        public List<PermissionCatalogNode> Children { get; set; } = new();
    }

    /// <summary>
    /// 按插件模块聚合的权限目录：菜单动作 + 无 UI 的独立 API。
    /// </summary>
    public interface IPermissionCatalog
    {
        Task<IReadOnlyList<PermissionCatalogNode>> GetTreeAsync();
    }
}
