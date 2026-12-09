using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ACLPlugins.Data.Operations.DTOs
{
    /// <summary>
    /// 数据导出模式
    /// </summary>
    public enum ExportMode
    {
        /// <summary>导出符合筛选条件的全量数据</summary>
        All = 0,

        /// <summary>仅导出表格勾选的数据</summary>
        Selected = 1,

        /// <summary>仅导出当前页可见的数据</summary>
        CurrentPage = 2
    }

    /// <summary>
    /// 通用数据导出请求 DTO
    /// </summary>
    public class ExportRequestDto
    {
        /// <summary>导出模式</summary>
        public ExportMode ExportMode { get; set; } = ExportMode.All;

        /// <summary>兼容前端字段名 <c>mode</c>（与 <see cref="ExportMode"/> 同步）。</summary>
        [JsonPropertyName("mode")]
        public ExportMode Mode
        {
            get => ExportMode;
            set => ExportMode = value;
        }

        /// <summary>DSL 过滤表达式（如 Code eq SUP123）</summary>
        public string? Filter { get; set; }

        /// <summary>排序表达式（如 CreatedAt desc, Code asc）</summary>
        public string? OrderBy { get; set; }

        /// <summary>当前页码（从 1 开始，仅当 ExportMode == CurrentPage 时起效）</summary>
        public int PageIndex { get; set; } = 1;

        /// <summary>每页条数（仅当 ExportMode == CurrentPage 时起效）</summary>
        public int PageSize { get; set; } = 20;

        /// <summary>勾选的主键 ID 集合（仅当 ExportMode == Selected 时起效）</summary>
        public List<object>? SelectedIds { get; set; }

        /// <summary>贪婪加载的关联属性列表</summary>
        public List<string>? Includes { get; set; }
    }
}
