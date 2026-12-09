using System.Collections.Generic;

namespace ACLPlugins.Data.Operations.DTOs
{
    /// <summary>
    /// Excel 数据导入响应结果 DTO
    /// </summary>
    public class ImportResultDto : ACLPlugins.Abstractions.Routing.ITraceIdCarrier
    {
        /// <summary>成功导入的记录数</summary>
        public int SuccessCount { get; set; }

        /// <summary>导入失败的记录数</summary>
        public int FailedCount { get; set; }

        /// <summary>处理消息提示</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>失败记录明细列表</summary>
        public List<ImportFailedRowDto> FailedRows { get; set; } = new();

        /// <summary>本次导入有失败行时的追踪号（只在外层；失败行不带）。由边界填写，导入服务不碰。</summary>
        public string? TraceId { get; set; }

        bool ACLPlugins.Abstractions.Routing.ITraceIdCarrier.NeedsTraceId => FailedCount > 0;
    }

    /// <summary>
    /// Excel 数据导入预校验预览响应结果 DTO
    /// </summary>
    public class ImportPreviewDto
    {
        /// <summary>总解析到的数据行数</summary>
        public int TotalCount { get; set; }

        /// <summary>校验通过行数</summary>
        public int ValidCount { get; set; }

        /// <summary>校验失败行数</summary>
        public int InvalidCount { get; set; }

        /// <summary>表头列名列表</summary>
        public List<string> Headers { get; set; } = new();

        /// <summary>校验通过的 Excel 行号（从 2 起）。确认导入时只提交这些行。</summary>
        public List<int> ValidRowIndexes { get; set; } = new();

        /// <summary>各行预校验详情（通过与失败都包含，便于预览）。确认导入用 <see cref="ValidRowIndexes"/>。</summary>
        public List<ImportPreviewRowDto> Rows { get; set; } = new();
    }

    /// <summary>
    /// 单行预校验详情 DTO
    /// </summary>
    public class ImportPreviewRowDto
    {
        /// <summary>Excel 文件中的实际行号（从 2 开始，第 1 行为表头）</summary>
        public int RowIndex { get; set; }

        /// <summary>是否校验通过</summary>
        public bool IsValid { get; set; }

        /// <summary>错误原因（校验失败时存在）</summary>
        public string? ErrorReason { get; set; }

        /// <summary>原始行数据键值对（Key 为 Excel 列名，Value 为单元格值）</summary>
        public Dictionary<string, object?> RowData { get; set; } = new();
    }

    /// <summary>
    /// 单行失败明细 DTO
    /// </summary>
    public class ImportFailedRowDto
    {
        /// <summary>Excel 文件中的实际行号（从 2 开始，第 1 行为表头）</summary>
        public int RowIndex { get; set; }

        /// <summary>失败原因描述</summary>
        public string Reason { get; set; } = string.Empty;

        public string Code { get; set; } = ACLPlugins.Abstractions.Routing.KnownErrorCodes.InvalidRequest;

        public static ImportFailedRowDto Of(int rowIndex, ACLPlugins.Abstractions.Routing.ClientReason reason, Dictionary<string, object?> rowData)
            => new() { RowIndex = rowIndex, Reason = reason.Message, Code = reason.Code, RowData = rowData };

        /// <summary>原始行数据键值对（Key 为 Excel 列名，Value 为单元格值）</summary>
        public Dictionary<string, object?> RowData { get; set; } = new();
    }

    /// <summary>
    /// 导出失败数据请求 DTO
    /// </summary>
    public class ExportFailedRequestDto
    {
        /// <summary>失败记录列表</summary>
        public List<ImportFailedRowDto> FailedRows { get; set; } = new();

        /// <summary>本次导入失败时的追踪号（只在外层；失败行不带）。</summary>
        public string? TraceId { get; set; }
    }
}
