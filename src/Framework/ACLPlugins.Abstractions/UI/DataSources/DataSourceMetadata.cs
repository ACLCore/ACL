namespace ACLPlugins.UI.Definition.DataSources;

public sealed record DataSourceColumn(string Field, string Title, int? Width = null);
public sealed record DataSourceTree(string NodeField, string ParentField, string? LeafField = null);
public sealed record DataSourceItem(
    string Key, string Label, object Data, bool Selectable = true,
    string? NodeKey = null, string? ParentNodeKey = null, bool? IsLeaf = null);
public sealed record DataSourceResponse(
    IReadOnlyList<DataSourceItem> Items, IReadOnlyList<string> UnavailableKeys,
    int? Total = null, int? PageIndex = null, int? PageSize = null, bool CoversAll = false);
