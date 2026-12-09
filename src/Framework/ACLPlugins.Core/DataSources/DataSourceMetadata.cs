using ACLPlugins.UI.Definition.ClientMetaModel;
namespace ACLPlugins.UI.Definition.DataSources;

public sealed record DataSourceMetadata(
    string Key, string Title, string ValueField, string DisplayField,
    IReadOnlyList<DataSourceColumn> Columns,
    IReadOnlyList<DataSourceParameter> Parameters,
    DataSourceTree? Tree = null, bool SupportsColumnQuery = false, IReadOnlyList<EntityPropertyMeta>? QueryProperties = null);
