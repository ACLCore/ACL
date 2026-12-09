namespace ACLPlugins.UI.Definition.DataSources;

[AttributeUsage(AttributeTargets.Class, Inherited=false)]
public sealed class DataSourceAttribute(string key) : Attribute
{
    public string Key { get; } = string.IsNullOrWhiteSpace(key) ? throw new ArgumentException("Data source key is required.") : key;
}
