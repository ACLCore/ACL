using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text;
using Microsoft.FluentUI.AspNetCore.Components;

namespace ACLPlugins.Host.Services;

/// <summary>
/// 本地离线 Iconify API 端点（/api/icons/{prefix}.json），直接从已引用的
/// Microsoft.FluentUI.AspNetCore.Components.Icons 程序集按需解析 SVG，
/// 避免内网环境请求外网 https://api.iconify.design。
/// </summary>
public static class LocalIconifyEndpoint
{
    private static readonly ConcurrentDictionary<string, IconEntry?> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, Assembly> VariantAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["regular"] = typeof(Microsoft.FluentUI.AspNetCore.Components.Icons.Regular.Size24.Home).Assembly,
        ["filled"] = typeof(Microsoft.FluentUI.AspNetCore.Components.Icons.Filled.Size24.Home).Assembly,
        ["light"] = Assembly.Load("Microsoft.FluentUI.AspNetCore.Components.Icons.Light"),
        ["color"] = Assembly.Load("Microsoft.FluentUI.AspNetCore.Components.Icons.Color"),
    };

    // 通过已知类型确认运行时真实的命名空间/嵌套分隔格式（`.` 或 `+`）
    private static readonly string RegularSampleFullName =
        typeof(Microsoft.FluentUI.AspNetCore.Components.Icons.Regular.Size24.Home).FullName!;

    private static readonly char SepBeforeSize = RegularSampleFullName.Contains("+Size24") ? '+' : '.';
    private static readonly char SepAfterSize = RegularSampleFullName.Contains("+Home") ? '+' : '.';

    public static void MapLocalIconify(this WebApplication app)
    {
        app.MapGet("/api/icons/{prefix}.json", (HttpContext http, string prefix, string? icons) =>
        {
            if (!string.Equals(prefix, "fluent", StringComparison.OrdinalIgnoreCase))
            {
                return Results.Json(new { prefix, icons = new Dictionary<string, object>(), not_found = ParseNames(icons) });
            }

            var found = new Dictionary<string, IconEntry>(StringComparer.Ordinal);
            var notFound = new List<string>();

            foreach (var name in ParseNames(icons))
            {
                var entry = Cache.GetOrAdd(name, ResolveFluentIcon);
                if (entry != null)
                    found[name] = entry;
                else
                    notFound.Add(name);
            }

            http.Response.Headers.CacheControl = notFound.Count == 0
                ? "public, max-age=86400"
                : "no-store";
            return Results.Json(new
            {
                prefix = "fluent",
                icons = found,
                not_found = notFound
            });
        }).AllowAnonymous().ShortCircuit();
    }

    private static IEnumerable<string> ParseNames(string? icons)
    {
        if (string.IsNullOrWhiteSpace(icons)) yield break;
        foreach (var part in icons.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            yield return part;
        }
    }

    private static IconEntry? ResolveFluentIcon(string iconName)
    {
        // Iconify fluent 命名格式：<kebab-name>-<size>-<variant>，例如 home-24-filled
        var parts = iconName.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return null;

        var variantRaw = parts[^1];
        var sizeRaw = parts[^2];
        if (!int.TryParse(sizeRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            return null;

        if (!VariantAssemblies.TryGetValue(variantRaw, out var asm))
            return null;

        var variantPascal = ToPascal(variantRaw);
        var className = ToPascal(parts[..^2]);

        foreach (var trySize in new[] { sizeRaw, "24", "20", "16", "48", "32", "12" }.Distinct())
        {
            var fullName = $"Microsoft.FluentUI.AspNetCore.Components.Icons.{variantPascal}{SepBeforeSize}Size{trySize}{SepAfterSize}{className}";

            var type = asm.GetType(fullName, throwOnError: false, ignoreCase: true);
            if (type == null) continue;

            if (Activator.CreateInstance(type) is not Icon icon || string.IsNullOrWhiteSpace(icon.Content))
                continue;

            var size = (int)icon.Size > 0 ? (int)icon.Size : int.Parse(trySize, CultureInfo.InvariantCulture);
            var body = icon.Content.Contains("fill=", StringComparison.OrdinalIgnoreCase)
                ? icon.Content
                : $"<g fill=\"currentColor\">{icon.Content}</g>";

            return new IconEntry(body, size, size);
        }

        return null;
    }

    private static string ToPascal(params string[] segments)
    {
        var sb = new StringBuilder();
        foreach (var seg in segments)
        {
            if (string.IsNullOrEmpty(seg)) continue;
            sb.Append(char.ToUpperInvariant(seg[0]));
            if (seg.Length > 1) sb.Append(seg[1..]);
        }
        return sb.ToString();
    }

    private sealed record IconEntry(string body, int width, int height);
}
