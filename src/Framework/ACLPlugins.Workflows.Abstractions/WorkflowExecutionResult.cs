namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 一次工作流触发或恢复的执行结果
/// </summary>
public sealed class WorkflowExecutionResult
{
    public long WorkflowInstanceId { get; }
    public long DefinitionId { get; }
    public string DefinitionName { get; }
    public string? CorrelationId { get; }
    public WorkflowStatus Status { get; }
    public IReadOnlyList<BlockingActivity> BlockingActivities { get; }
    public IReadOnlyList<string> ExecutedActivities { get; }
    public IReadOnlyList<WorkflowStepLog> StepLogs { get; }
    public IReadOnlyDictionary<string, object?> Output { get; }
    public string? FaultMessage { get; }

    public WorkflowExecutionResult(WorkflowExecutionContext context)
    {
        WorkflowInstanceId = context.WorkflowInstanceId;
        DefinitionId = context.DefinitionId;
        DefinitionName = context.DefinitionName;
        CorrelationId = context.CorrelationId;
        Status = context.Status;
        BlockingActivities = context.BlockingActivities.ToArray();
        ExecutedActivities = context.ExecutedActivities.ToArray();
        StepLogs = context.StepLogs.ToArray();
        Output = new Dictionary<string, object?>(context.Output, StringComparer.OrdinalIgnoreCase);
        FaultMessage = context.FaultMessage;
    }

    public static WorkflowExecutionResult Started(long workflowInstanceId, WorkflowStatus status = WorkflowStatus.Executing) => new(
        workflowInstanceId: workflowInstanceId,
        definitionId: 0,
        definitionName: string.Empty,
        correlationId: null,
        status: status,
        faultMessage: null);

    public static WorkflowExecutionResult Unavailable(string message) => new(
        workflowInstanceId: 0,
        definitionId: 0,
        definitionName: string.Empty,
        correlationId: null,
        status: WorkflowStatus.Idle,
        faultMessage: message);

    private WorkflowExecutionResult(
        long workflowInstanceId,
        long definitionId,
        string definitionName,
        string? correlationId,
        WorkflowStatus status,
        string? faultMessage)
    {
        WorkflowInstanceId = workflowInstanceId;
        DefinitionId = definitionId;
        DefinitionName = definitionName;
        CorrelationId = correlationId;
        Status = status;
        BlockingActivities = [];
        ExecutedActivities = [];
        StepLogs = [];
        Output = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        FaultMessage = faultMessage;
    }
}
