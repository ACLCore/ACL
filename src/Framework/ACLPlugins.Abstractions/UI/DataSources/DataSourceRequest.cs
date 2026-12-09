using System.Text.Json.Serialization;
namespace ACLPlugins.UI.Definition.DataSources;

[JsonConverter(typeof(JsonStringEnumConverter<QueryPurpose>))]
public enum QueryPurpose { Candidate, SelectedValues }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class DataSourceRequest
{
    public QueryPurpose Purpose { get; init; } = QueryPurpose.Candidate;
    public string? Keyword { get; init; }
    public Dictionary<string,string> QueryValues { get; init; } = new();
    public string? SortField { get; init; }
    public string? SortOrder { get; init; }
    public Dictionary<string,List<string>> ColumnFilters { get; init; } = new();
    public Dictionary<string, System.Text.Json.JsonElement> Parameters { get; init; } = new();
    public List<string>? SelectedKeys { get; init; }
    public int? PageIndex { get; init; }
    public int? PageSize { get; init; }

    public void Validate(int maxPageSize = 200, int maxSelectedKeys = 200)
    {
        if (!Enum.IsDefined(Purpose)) throw new ArgumentException("Unknown query purpose.");
        if (Parameters is null || Parameters.Count > 32) throw new ArgumentException("Invalid parameters.");
        if(QueryValues is null || QueryValues.Count>32 || QueryValues.Any(pair=>string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length>128 || pair.Value is null || pair.Value.Length>512))throw new ArgumentException("Invalid query fields.");
        if (ColumnFilters is null || ColumnFilters.Count > 32 || ColumnFilters.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length>128 || pair.Value is null || pair.Value.Count>200 || pair.Value.Any(value=>value is null || value.Length>512)))
            throw new ArgumentException("Invalid column filters.");
        if ((SortField is null) != (SortOrder is null) || SortField?.Length>128 || SortOrder is not (null or "asc" or "desc"))throw new ArgumentException("Invalid sort.");
        if (Keyword?.Length > 256) throw new ArgumentException("Request text exceeds limit.");
        if (Purpose == QueryPurpose.SelectedValues)
        {
            if (Keyword is not null || PageIndex is not null || PageSize is not null || SortField is not null || ColumnFilters.Count>0 || QueryValues.Count>0)
                throw new ArgumentException("SelectedValues does not accept candidate search or pagination.");
            if (SelectedKeys is null || SelectedKeys.Count > maxSelectedKeys || SelectedKeys.Any(k => string.IsNullOrWhiteSpace(k) || k.Length > 512))
                throw new ArgumentException("Invalid selected keys.");
        }
        else
        {
            if (SelectedKeys is not null) throw new ArgumentException("Candidate does not accept selected keys.");
            if (PageIndex is <= 0 || PageSize is <= 0 || PageSize > maxPageSize)
                throw new ArgumentException("Invalid pagination.");
        }
    }
}
