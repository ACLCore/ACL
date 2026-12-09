using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace ACLPlugins.Commands;

/// <summary>批量追加关系时被拒的一项：原始输入（工号、角色编码或 Id）与原因。</summary>
public sealed record LinkAppendIssue(string Input, string Reason, string Code = ACLPlugins.Abstractions.Routing.KnownErrorCodes.InvalidRequest)
{
    /// <summary>原因文字 + 码（码表同顶层 error.code）。</summary>
    public static LinkAppendIssue Of(string input, ACLPlugins.Abstractions.Routing.ClientReason reason) => new(input, reason.Message, reason.Code);
}

/// <summary>批量追加关系时实际写入的一项。</summary>
public sealed record LinkAppendItem(long Id, string Code, string Name);

/// <summary>
/// 「从目录多选，往子表追加关系行」的结果：哪些加进去了，哪些没加以及为什么。
/// 前端按 added / rejected 自己提示（命令网关在结果带 Data 时只回传 Data，Refresh 到不了前端）。
/// </summary>
public sealed class LinkAppendResult : ACLPlugins.Abstractions.Routing.ITraceIdCarrier
{
    public List<LinkAppendItem> Added { get; } = new();

    public List<LinkAppendIssue> Rejected { get; } = new();

    [JsonPropertyName("traceId")]
    public string? TraceId { get; set; }

    bool ACLPlugins.Abstractions.Routing.ITraceIdCarrier.NeedsTraceId => Rejected.Count > 0;

    /// <summary>有生效项时刷新表格并提示；全部被拒时只返回原因，不刷新。</summary>
    public CommandResult ToCommandResult(string unit)
    {
        var data = new
        {
            added = Added.Select(a => new { id = a.Id, code = a.Code, name = a.Name }).ToList(),
            rejected = Rejected.Select(r => new { input = r.Input, reason = r.Reason, code = r.Code }).ToList()
        };

        if (Added.Count == 0)
        {
            var ok = CommandResult.Ok(data);
            ok.PartialFailure = Rejected.Count > 0;
            return ok;
        }

        var message = Rejected.Count == 0
            ? $"已添加 {Added.Count} {unit}"
            : $"已添加 {Added.Count} {unit}，{Rejected.Count} 项未添加";
        var refresh = CommandResult.Refresh(message);
        refresh.Data = data;
        refresh.PartialFailure = Rejected.Count > 0;
        return refresh;
    }
}
