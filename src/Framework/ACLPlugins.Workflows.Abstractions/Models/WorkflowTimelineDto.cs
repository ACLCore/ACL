namespace ACLPlugins.Workflows.Abstractions.Models;

/// <summary>
/// 工作流展示时间轴 DTO
/// </summary>
public sealed class WorkflowTimelineDto
{
    public long WorkflowInstanceId { get; set; }
    public long DefinitionId { get; set; }
    public string DefinitionName { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public WorkflowStatus Status { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    /// <summary>
    /// 时间轴步骤列表
    /// </summary>
    public List<WorkflowTimelineStepDto> Steps { get; set; } = [];
}

public sealed class WorkflowTimelineStepDto
{
    public string ActivityId { get; set; } = string.Empty;
    public string ActivityName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// 步骤状态：Completed, InProgress, Pending, Faulted
    /// </summary>
    public string StepStatus { get; set; } = "Pending";

    /// <summary>
    /// 操作人/经办人
    /// </summary>
    public string? Operator { get; set; }

    /// <summary>
    /// 处理意见/批注
    /// </summary>
    public string? Comment { get; set; }

    /// <summary>
    /// 处理时间
    /// </summary>
    public DateTime? ExecutedAt { get; set; }
}

/// <summary>
/// 设计器运行日志中的实例摘要
/// </summary>
public sealed class WorkflowRunLogDto
{
    public long InstanceId { get; set; }
    public long DefinitionId { get; set; }
    public int DefinitionVersion { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public WorkflowStatus Status { get; set; }
    public string CurrentNode { get; set; } = string.Empty;
    public string DefinitionName { get; set; } = string.Empty;
    public IReadOnlyList<string> ExecutedActivityIds { get; set; } = [];
    public IReadOnlyList<string> BlockingActivityIds { get; set; } = [];
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? FaultMessage { get; set; }
    public string? StateJson { get; set; }
    public string? BlockingJson { get; set; }
    public IReadOnlyList<WorkflowStepLog> Steps { get; set; } = [];

    public DateTime? EndedAt => WorkflowInstanceRuntime.FormatEndedAt(Status, UpdatedAt);
    public string DurationText => WorkflowInstanceRuntime.FormatDurationText(CreatedAt, UpdatedAt);

    public string StatusCssClass => Status switch
    {
        WorkflowStatus.Finished => "wf-runlog-ok",
        WorkflowStatus.Faulted => "wf-runlog-fail",
        _ => ""
    };
}

public sealed class WorkflowRunCounts
{
    public int Total { get; init; }
    public int Success { get; init; }
    public int Failed { get; init; }
    public int Executing { get; init; }
    public int Halted { get; init; }
}
