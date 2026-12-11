using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace ACLPlugins.Commands;

/// <summary>
/// 视图命令基础处理器抽象基类。
/// 提供结构化入参自动解析、类型转换及完整的生命周期钩子（OnExecuting -> ExecuteCore -> OnExecuted）。
/// </summary>
/// <typeparam name="TData">数据 Payload 反序列化的目标类型</typeparam>
/// <typeparam name="TResult">命令执行返回结果的类型</typeparam>
public abstract class ViewCommandHandler<TData, TResult> : ICommandHandler
{
    private static readonly JsonSerializerOptions ArgsJsonOptions = ACLPlugins.Abstractions.Json.AclJsonDefaults.Options;
    private static JsonSerializerOptions DataJsonOptions => ACLPlugins.Abstractions.Json.AclJsonDefaults.OptionsFor(typeof(TData));

    public async Task<object?> HandleAsync(string payloadJson)
    {
        ViewCommandArgs args;
        TData? data = default;

        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            args = new ViewCommandArgs();
        }
        else
        {
            try
            {
                using var doc = JsonDocument.Parse(payloadJson);
                if (doc.RootElement.ValueKind == JsonValueKind.Array
                    && TryReadSelectedIds(doc.RootElement, out var selectedIds))
                {
                    // 工具栏把当前行主键以字符串数组发出，雪花 ID 不能先转成 JS number。
                    args = new ViewCommandArgs { DataJson = payloadJson, SelectedIds = selectedIds };
                    data = TryDeserialize<TData>(payloadJson);
                }
                else
                {
                    var parsedArgs = JsonSerializer.Deserialize<ViewCommandArgs>(payloadJson, ArgsJsonOptions);
                    if (parsedArgs != null && (!string.IsNullOrEmpty(parsedArgs.DataJson) || parsedArgs.SelectedIds.Count > 0 || !string.IsNullOrEmpty(parsedArgs.ViewCode)))
                    {
                        args = parsedArgs;
                        if (!string.IsNullOrWhiteSpace(args.DataJson))
                            data = TryDeserialize<TData>(args.DataJson);
                    }
                    else
                    {
                        args = new ViewCommandArgs { DataJson = payloadJson };
                        data = JsonSerializer.Deserialize<TData>(payloadJson, DataJsonOptions);
                    }
                }
            }
            catch
            {
                args = new ViewCommandArgs { DataJson = payloadJson };
                data = TryDeserialize<TData>(payloadJson);
            }
        }

        await OnExecutingAsync(data, args);
        var result = await ExecuteCoreAsync(data, args);
        await OnExecutedAsync(data, result, args);

        return result;
    }

    /// <summary>
    /// 命令执行前钩子（用于入参校验、状态预检等）
    /// </summary>
    /// <summary>
    /// 纯主键数组（数字或数字字符串）记入 <see cref="ViewCommandArgs.SelectedIds"/>。
    /// 对象数组留给 <typeparamref name="TData"/>，避免把实体列表当成选中行。
    /// </summary>
    private static bool TryReadSelectedIds(JsonElement array, out List<long> ids)
    {
        ids = new List<long>();
        foreach (var el in array.EnumerateArray())
        {
            if (el.ValueKind == JsonValueKind.String)
            {
                if (!long.TryParse(el.GetString(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var sid))
                    return false;
                ids.Add(sid);
            }
            else if (el.ValueKind == JsonValueKind.Number)
            {
                if (!el.TryGetInt64(out var nid))
                    return false;
                ids.Add(nid);
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private static T? TryDeserialize<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, ACLPlugins.Abstractions.Json.AclJsonDefaults.OptionsFor(typeof(T)));
        }
        catch
        {
            return default;
        }
    }

    protected virtual Task OnExecutingAsync(TData? data, ViewCommandArgs args) => Task.CompletedTask;

    /// <summary>
    /// 命令核心业务逻辑实现
    /// </summary>
    protected abstract Task<TResult?> ExecuteCoreAsync(TData? data, ViewCommandArgs args);

    /// <summary>
    /// 命令执行后钩子（用于结果日志、审计通知、推送更新等）
    /// </summary>
    protected virtual Task OnExecutedAsync(TData? data, TResult? result, ViewCommandArgs args) => Task.CompletedTask;
}
