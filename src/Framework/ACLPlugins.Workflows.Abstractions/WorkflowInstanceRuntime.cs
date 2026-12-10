using System.Text.Encodings.Web;
using System.Text.Json;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// WorkflowInstance 四个运行时 JSON 列（State / Blocking / Executed / StepLog）的唯一编解码点。
/// 读一律宽松：列损坏时退回空集合，列表页与运行日志不能因为一行脏数据整页打不开。
/// 写一律严格：写不出去就抛，绝不能把整列静默落成 "{}"，那等于悄悄抹掉这一单的运行状态。
/// </summary>
public static class WorkflowInstanceRuntime
{
    public const string EmptyObject = "{}";
    public const string EmptyArray = "[]";

    /// <summary>
    /// 同一列的历史数据存在 PascalCase 与 camelCase 两种写法，读侧统一放宽大小写。
    /// </summary>
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// 存库与展示共用：中文直接输出不转义为 \uXXXX，引号用 \" 而不是 \u0022。
    /// </summary>
    public static JsonSerializerOptions WriteOptions { get; } = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static JsonSerializerOptions PrettyWriteOptions { get; } = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static Dictionary<string, object?> ReadState(string? json)
    {
        var state = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json) || json == EmptyObject) return state;

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, object?>>(json, ReadOptions);
            if (parsed == null) return state;

            foreach (var pair in parsed)
            {
                state[pair.Key] = pair.Value;
            }
        }
        catch (JsonException)
        {
            state.Clear();
        }

        return state;
    }

    public static List<BlockingActivity> ReadBlockings(string? json) => ReadArray<BlockingActivity>(json);

    public static List<string> ReadExecuted(string? json) => ReadArray<string>(json);

    public static List<WorkflowStepLog> ReadStepLogs(string? json) => ReadArray<WorkflowStepLog>(json);

    public static string WriteState(IDictionary<string, object?> state)
        => state.Count == 0 ? EmptyObject : Write(state, "StateJson");

    public static string WriteBlockings(IReadOnlyCollection<BlockingActivity> blockings)
        => blockings.Count == 0 ? EmptyArray : Write(blockings, "BlockingJson");

    public static string WriteExecuted(IReadOnlyCollection<string> executed)
        => executed.Count == 0 ? EmptyArray : Write(executed, "ExecutedJson");

    public static string WriteStepLogs(IReadOnlyCollection<WorkflowStepLog> steps)
        => steps.Count == 0 ? EmptyArray : Write(steps, "StepLogJson");

    public static DateTime? FormatEndedAt(WorkflowStatus status, DateTime? updatedAt)
        => status is WorkflowStatus.Finished or WorkflowStatus.Faulted
            && updatedAt is { } ended
            && ended != default
            ? ended
            : null;

    public static string FormatDurationText(DateTime? createdAt, DateTime? updatedAt)
    {
        if (createdAt is not { } start || start == default) return string.Empty;
        var end = updatedAt is { } updated && updated != default ? updated : DateTime.UtcNow;
        return WorkflowStepLog.FormatDuration((long)(end - start).TotalMilliseconds) ?? string.Empty;
    }

    /// <summary>仅用于界面展示：序列化失败时返回 null，不用于存库。</summary>
    public static string? WritePretty(IDictionary<string, object?>? bag)
    {
        if (bag == null || bag.Count == 0) return null;
        try
        {
            return JsonSerializer.Serialize(bag, PrettyWriteOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static List<T> ReadArray<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == EmptyArray) return [];

        try
        {
            return JsonSerializer.Deserialize<List<T>>(json, ReadOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Write<T>(T value, string column)
    {
        try
        {
            return JsonSerializer.Serialize(value, WriteOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new InvalidOperationException(
                $"工作流实例的 {column} 无法序列化，已放弃保存以避免覆盖原有运行状态（详情见服务器日志）。", ex);
        }
    }
}
