using System.Text.Json;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流执行期上下文：实例状态、输入输出、执行历史与阻断节点。
/// </summary>
public sealed class WorkflowExecutionContext
{
    public long WorkflowInstanceId { get; set; }
    public long DefinitionId { get; set; }
    public string DefinitionName { get; set; } = string.Empty;
    public string? CorrelationId { get; set; }
    public WorkflowStatus Status { get; set; } = WorkflowStatus.Idle;

    /// <summary>
    /// 本次唤醒或启动时传入的外部输入数据
    /// </summary>
    public IDictionary<string, object?> Input { get; }

    /// <summary>
    /// 工作流产生的输出数据
    /// </summary>
    public IDictionary<string, object?> Output { get; }

    /// <summary>
    /// 工作流持久化状态字典（随实例保存并在后续 Resume 恢复）
    /// </summary>
    public IDictionary<string, object?> State { get; }

    /// <summary>
    /// 模块变量目录的当前快照（不存数据库）；当前实例的 State / Input 同名时会覆盖它。
    /// </summary>
    public IReadOnlyDictionary<string, string> Globals { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 当前阻断中的节点集合
    /// </summary>
    public List<BlockingActivity> BlockingActivities { get; }

    /// <summary>
    /// 本次执行周期内访问过的 ActivityId 序列
    /// </summary>
    public List<string> ExecutedActivities { get; } = [];

    /// <summary>
    /// 每个节点的入参/出参流水（含历史 Resume 已写下的步骤）
    /// </summary>
    public List<WorkflowStepLog> StepLogs { get; } = [];

    /// <summary>
    /// 发生异常时的错误信息
    /// </summary>
    public string? FaultMessage { get; set; }

    /// <summary>
    /// 当前栈帧的父级调用上下文。GetState 沿作用域链上溯；SetState 只写本帧。
    /// </summary>
    public WorkflowExecutionContext? Parent { get; init; }

    /// <summary>
    /// 设计期沙箱调试。调度器按活动 SideEffect 拦截外部副作用；活动体内的 IsDryRun 仅为双保险。
    /// </summary>
    public bool IsDryRun { get; init; }

    public WorkflowExecutionContext(
        long workflowInstanceId,
        long definitionId,
        string definitionName,
        string? correlationId = null,
        IDictionary<string, object?>? input = null,
        IDictionary<string, object?>? state = null,
        IEnumerable<BlockingActivity>? blockingActivities = null)
    {
        WorkflowInstanceId = workflowInstanceId;
        DefinitionId = definitionId;
        DefinitionName = definitionName;
        CorrelationId = correlationId;
        Input = input ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        Output = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        State = state ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        BlockingActivities = blockingActivities?.ToList() ?? [];
    }

    public T? GetInput<T>(string key)
    {
        if (Input.TryGetValue(key, out var val) && val != null)
        {
            if (val is T typed) return typed;
            if (val is JsonElement json) return json.Deserialize<T>();
            try
            {
                return (T)Convert.ChangeType(val, typeof(T));
            }
            catch
            {
                return default;
            }
        }
        return default;
    }

    public T? GetState<T>(string key)
    {
        if (State.TryGetValue(key, out var val) && val != null)
        {
            return ConvertValue<T>(val);
        }

        if (Parent != null && !State.ContainsKey(key))
        {
            return Parent.GetState<T>(key);
        }

        return default;
    }

    /// <summary>
    /// 占位符取值：本帧 State → 父 State → Input → 模块变量。
    /// </summary>
    public string? ResolvePlaceholder(string key)
    {
        if (string.Equals(key, "CorrelationId", StringComparison.OrdinalIgnoreCase))
            return CorrelationId ?? string.Empty;
        if (string.Equals(key, "InstanceId", StringComparison.OrdinalIgnoreCase))
            return WorkflowInstanceId.ToString();

        var fromState = GetState<object?>(key);
        if (fromState != null) return fromState.ToString();

        if (Input.TryGetValue(key, out var fromInput) && fromInput != null)
            return fromInput.ToString();

        return Globals.TryGetValue(key, out var fromGlobal) ? fromGlobal : null;
    }

    /// <summary>只写入当前栈帧，不会穿透到父流程。</summary>
    public void SetState(string key, object? value) => State[key] = value;
    public void SetOutput(string key, object? value) => Output[key] = value;

    private static T? ConvertValue<T>(object val)
    {
        if (val is T typed) return typed;
        if (val is JsonElement json) return json.Deserialize<T>();
        try
        {
            return (T)Convert.ChangeType(val, typeof(T));
        }
        catch
        {
            return default;
        }
    }

    public void AddBlockingActivity(string activityId, string activityName)
    {
        if (!BlockingActivities.Any(x => x.ActivityId == activityId))
        {
            BlockingActivities.Add(new BlockingActivity(activityId, activityName));
        }
    }

    public void RemoveBlockingActivity(string activityId)
    {
        BlockingActivities.RemoveAll(x => x.ActivityId == activityId);
    }
}
