using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ACLPlugins.Workflows.Models;

/// <summary>
/// 工作流定义中的单个节点记录
/// </summary>
public sealed class ActivityRecord
{
    public string ActivityId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? DisplayName { get; set; }
    public bool IsStart { get; set; }
    public JsonObject? Properties { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
}

/// <summary>
/// 工作流定义中的节点连线/转移记录
/// </summary>
public sealed class TransitionRecord
{
    public string SourceActivityId { get; set; } = string.Empty;
    public string SourceOutcomeName { get; set; } = "Done";
    public string DestinationActivityId { get; set; } = string.Empty;
}

/// <summary>
/// 工作流蓝图（DefinitionJson 的强类型反序列化对象）
/// </summary>
public sealed class WorkflowBlueprint
{
    public List<ActivityRecord> Activities { get; set; } = [];
    public List<TransitionRecord> Transitions { get; set; } = [];

    /// <summary>
    /// 定义级默认变量，启动实例时写入 context.State（已有键不覆盖）。
    /// </summary>
    public Dictionary<string, object?> Variables { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public ActivityRecord? FindStartActivity(string activityName)
    {
        AssignStartFromGraph();
        return Activities.FirstOrDefault(a => a.IsStart && string.Equals(a.Name, activityName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 起点规则：在所有没有入线的节点里，取画布位置最靠前（Y 较小，其次 X 较小）的节点。
    /// 全是环时退化为整图最靠前的节点。
    /// </summary>
    public ActivityRecord? AssignStartFromGraph()
    {
        foreach (var activity in Activities)
        {
            activity.IsStart = false;
        }

        if (Activities.Count == 0)
        {
            return null;
        }

        var incoming = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var transition in Transitions)
        {
            if (!string.IsNullOrWhiteSpace(transition.DestinationActivityId))
            {
                incoming.Add(transition.DestinationActivityId);
            }
        }

        var roots = Activities
            .Where(a => !string.IsNullOrWhiteSpace(a.ActivityId) && !incoming.Contains(a.ActivityId))
            .ToList();
        if (roots.Count == 0)
        {
            roots = Activities.Where(a => !string.IsNullOrWhiteSpace(a.ActivityId)).ToList();
        }

        if (roots.Count == 0)
        {
            roots = Activities.ToList();
        }

        var start = roots
            .OrderBy(a => a.Y)
            .ThenBy(a => a.X)
            .ThenBy(a => a.ActivityId, StringComparer.OrdinalIgnoreCase)
            .First();
        start.IsStart = true;
        return start;
    }

    public ActivityRecord? GetActivity(string activityId)
    {
        return Activities.FirstOrDefault(a => string.Equals(a.ActivityId, activityId, StringComparison.OrdinalIgnoreCase));
    }

    public IEnumerable<ActivityRecord> GetNextActivities(string sourceActivityId, string outcome)
    {
        var nextIds = Transitions
            .Where(t => string.Equals(t.SourceActivityId, sourceActivityId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(t.SourceOutcomeName, outcome, StringComparison.OrdinalIgnoreCase))
            .Select(t => t.DestinationActivityId);

        foreach (var id in nextIds)
        {
            var next = GetActivity(id);
            if (next != null)
            {
                yield return next;
            }
        }
    }

    public static WorkflowBlueprint FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new WorkflowBlueprint();
        try
        {
            var blueprint = JsonSerializer.Deserialize<WorkflowBlueprint>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? new WorkflowBlueprint();
            blueprint.AssignStartFromGraph();
            return blueprint;
        }
        catch
        {
            return new WorkflowBlueprint();
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>
    /// 保存、调试、导出共用。中文按 UTF-8 原文写出，与框架 JSON 编码器、运行时 JSON 列一致。
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}
