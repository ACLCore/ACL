using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.UI.Definition.DataSources;

/// <summary>从页面字段和命令绑定生成数据源权限依赖，每代模块只编译一次。</summary>
public sealed class DataSourcePermissionProvider(DataSourceRegistry sources, ModulePageDefinitions pages)
    : IPermissionDependencyProvider
{
    private readonly Lazy<PermissionImplication[]> compiled = new(() => Compile(sources, pages.GetAll().ToArray()));

    public IEnumerable<PermissionImplication> GetImplications() => compiled.Value;

    public static PermissionImplication[] Compile(DataSourceRegistry sources, IReadOnlyList<EntityViewMeta> pages)
    {
        var registered = sources.GetSources().ToDictionary(source => source.Key, StringComparer.Ordinal);
        var edges = new HashSet<PermissionImplication>();
        var cached = new Dictionary<EntityViewMeta, string[]>();
        var visiting = new HashSet<EntityViewMeta>();

        string[] PageSources(EntityViewMeta page)
        {
            if (cached.TryGetValue(page, out var keys)) return keys;
            if (!visiting.Add(page))
                throw new InvalidOperationException($"Cyclic embedded page source dependency: {page.ViewCode}.");

            var result = page.BoundLookupKeys().ToHashSet(StringComparer.Ordinal);
            if (page.EditContentViewType is { } type)
            {
                var target = pages.SingleOrDefault(candidate => candidate.PageViewClass == type.Name
                    && candidate.ModuleCode == type.Assembly.GetName().Name)
                    ?? throw new InvalidOperationException($"Unregistered edit page: {type.FullName}.");
                result.UnionWith(PageSources(target));
            }

            void EmbeddedParts(LayoutNodeMeta? layout)
            {
                if (layout == null) return;
                if (layout.Content == nameof(LayoutContentKind.Part) && !string.IsNullOrWhiteSpace(layout.ViewCode))
                {
                    var target = pages.SingleOrDefault(candidate => string.Equals(candidate.ViewCode,layout.ViewCode,StringComparison.OrdinalIgnoreCase));
                    if (target?.IsPart == true) result.UnionWith(PageSources(target));
                }
                foreach (var child in layout.Nodes) EmbeddedParts(child);
            }

            EmbeddedParts(page.Layout);
            visiting.Remove(page);
            return cached[page] = result.ToArray();
        }

        void Add(string permission, string key)
        {
            if (!registered.TryGetValue(key, out var source))
                throw new InvalidOperationException($"Unregistered data source: {key}.");
            edges.Add(new(permission, source.PermissionCode));
        }

        foreach (var page in pages)
        {
            var keys = PageSources(page);
            if (!page.IsPart && !string.IsNullOrWhiteSpace(page.ModuleKey))
            {
                var code = string.IsNullOrWhiteSpace(page.ViewCode) ? page.EntityName : page.ViewCode;
                foreach (var key in keys) Add(PermissionCodes.ForAction(page.ModuleKey, code, "View"), key);
            }

            foreach (var command in page.Commands)
            {
                var dependencies = (command.BuiltInAction is "AddRow" or "EditRow" or "SaveData" ? keys : []).AsEnumerable();
                if (command.Selection is { } selection)
                {
                    if (selection.Presentation != "Lookup")
                        throw new InvalidOperationException("Command selection requires a lookup presentation.");
                    dependencies = dependencies.Append(selection.SourceKey);
                }

                var actual = dependencies.Distinct(StringComparer.Ordinal).ToArray();
                if (actual.Length == 0) continue;
                if (command.AllowAnonymous || string.IsNullOrWhiteSpace(command.PermissionCode))
                    throw new InvalidOperationException("Anonymous commands cannot grant data source permissions.");
                foreach (var key in actual) Add(command.PermissionCode, key);
            }
        }

        return edges.OrderBy(edge => edge.Source, StringComparer.Ordinal)
            .ThenBy(edge => edge.Target, StringComparer.Ordinal).ToArray();
    }
}
