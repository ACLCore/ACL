using System;
using System.Collections.Generic;

namespace ACLPlugins.Commands;

/// <summary>
/// 视图命令的结构化入参模型。
/// 用于封装从 UI 端传入的视图编码、数据 Payload 以及选中行主键等上下文信息。
/// </summary>
public class ViewCommandArgs
{
    /// <summary>
    /// 页面/视图编码（如 "Supplier"）
    /// </summary>
    public string? ViewCode { get; set; }

    /// <summary>
    /// JSON 格式的实体数据 Payload
    /// </summary>
    public string? DataJson { get; set; }

    /// <summary>
    /// 当前在数据表格中选中的记录主键集合
    /// </summary>
    public List<long> SelectedIds { get; set; } = new();

    /// <summary>
    /// 扩展动态参数字典
    /// </summary>
    public Dictionary<string, object?> Parameters { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
