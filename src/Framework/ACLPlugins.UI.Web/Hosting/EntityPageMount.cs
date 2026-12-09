using Microsoft.AspNetCore.WebUtilities;

namespace ACLPlugins.Core.Hosting;

/// <summary>
/// 实体页路由 → Vue 挂载请求。容器按 ViewCode 稳定，id / Pass 只进 props 和身份。
/// </summary>
public static class EntityPageMount
{
    public const string RendererUrl = "/_content/ACLPlugins.Core/vue-components/views/AclPageRenderer.vue";

    public static string ContainerId(string entityName)
    {
        if (string.IsNullOrWhiteSpace(entityName))
            throw new ArgumentException("实体名不能为空。", nameof(entityName));
        return $"vue-app-entity-{entityName}";
    }

    public static VueMountRequest FromRoute(string entityName, string? recordId, string navigationUri)
    {
        var containerId = ContainerId(entityName);
        var context = ParseContext(navigationUri);
        var identity = BuildIdentity(containerId, recordId, context);
        return new VueMountRequest(
            containerId,
            RendererUrl,
            identity,
            new EntityPageVueProps(entityName, recordId, context));
    }

    public static IReadOnlyDictionary<string, string> ParseContext(string navigationUri)
    {
        var query = ParseQuery(navigationUri);
        return query
            .Where(kv => !string.Equals(kv.Key, "id", StringComparison.OrdinalIgnoreCase)
                      && !string.Equals(kv.Key, "title", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(kv => kv.Key, kv => kv.Value.ToString(), StringComparer.OrdinalIgnoreCase);
    }

    public static string BuildIdentity(string containerId, string? recordId, IReadOnlyDictionary<string, string> context)
    {
        var extras = (context ?? new Dictionary<string, string>())
            .Select(kv => kv.Key + "=" + kv.Value)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase);
        return containerId + "|id=" + (recordId ?? "") + "|" + string.Join("&", extras);
    }

    private static Dictionary<string, Microsoft.Extensions.Primitives.StringValues> ParseQuery(string navigationUri)
    {
        // Linux 上 "/view/X?a=1" 会被当成 file:// 绝对地址，查询串取不到；只认 http(s) 绝对地址，其余按站内相对路径处理。
        if (!Uri.TryCreate(navigationUri, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            uri = new Uri(new Uri("http://localhost/"), navigationUri);
        return QueryHelpers.ParseQuery(uri.Query);
    }
}

/// <summary>与 <c>AclPageRenderer.vue</c> props 对齐（Blazor JS interop 默认 camelCase）。</summary>
public sealed class EntityPageVueProps
{
    public EntityPageVueProps(string entityName, string? recordId, IReadOnlyDictionary<string, string> context)
    {
        EntityName = entityName;
        RecordId = recordId;
        Context = context;
    }

    public string EntityName { get; }
    public string? RecordId { get; }
    public IReadOnlyDictionary<string, string> Context { get; }
}
