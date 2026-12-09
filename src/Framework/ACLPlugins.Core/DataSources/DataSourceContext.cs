using ACLPlugins.Core.Framework;
using Microsoft.Extensions.DependencyInjection;
namespace ACLPlugins.UI.Definition.DataSources;
public sealed class DataSourceContext
{
    private readonly IServiceProvider services;
    private readonly ValidatedParameters parameters;
    internal DataSourceContext(IServiceProvider services, DataSourceRequest request, ValidatedParameters parameters)
    { this.services=services; Request=request; this.parameters=parameters; }
    internal DataSourceRequest Request { get; }
    internal IServiceProvider Services => services;
    public QueryPurpose Purpose => Request.Purpose;
    public int PageIndex => Request.PageIndex ?? 1;
    public int PageSize => Request.PageSize ?? 20;
    public T GetRequiredService<T>() where T:notnull => services.GetRequiredService<T>();
    public bool TryGet<T>(string name,out T value) => parameters.TryGet(name,out value);
    public T Require<T>(string name) => parameters.Require<T>(name);
    public bool HasKeyword(out string keyword)
    { keyword=Request.Keyword?.Trim() ?? ""; return Purpose==QueryPurpose.Candidate && keyword.Length>0; }
    public IReadOnlyList<T> SelectedKeys<T>()
    {
        if (Purpose!=QueryPurpose.SelectedValues) throw new InvalidOperationException("Not a resolve request.");
        return (Request.SelectedKeys ?? []).Distinct(StringComparer.Ordinal).Select(key =>
            typeof(T)==typeof(string) ? (T)(object)key : typeof(T)==typeof(Guid) ? (T)(object)Guid.Parse(key) : (T)Convert.ChangeType(key,typeof(T),System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    }
}
