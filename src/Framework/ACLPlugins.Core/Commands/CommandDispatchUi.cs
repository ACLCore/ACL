using System.Text.Json;

namespace ACLPlugins.Commands;

/// <summary>
/// 命令调度结果在前端 / Host UI 桥接层的展示语义。
/// </summary>
public static class CommandDispatchUi
{
    public static bool IsCancelled(CommandResult result)
    {
        if (result.Data == null)
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(result.Data));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (root.TryGetProperty("cancelled", out var c) && c.ValueKind == JsonValueKind.True)
            {
                return true;
            }

            if (root.TryGetProperty("Cancelled", out var c2) && c2.ValueKind == JsonValueKind.True)
            {
                return true;
            }
        }
        catch
        {
            // ignore malformed payload
        }

        return false;
    }
}
