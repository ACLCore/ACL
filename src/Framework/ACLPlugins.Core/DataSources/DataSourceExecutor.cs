using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Reflection;
namespace ACLPlugins.UI.Definition.DataSources;

public sealed class DataSourceRegistry
{
    private readonly IReadOnlyDictionary<string,FieldDataSource> sources;
    public DataSourceRegistry(IEnumerable<FieldDataSource> sources)
    {
        var map=new Dictionary<string,FieldDataSource>(StringComparer.Ordinal);
        foreach(var source in sources) {
            if(string.IsNullOrWhiteSpace(source.Key) || source.Key.Contains(':') || string.IsNullOrWhiteSpace(source.PermissionCode))
                throw new InvalidOperationException("Data source key and permission are required.");
            _=source.Describe();
            if(!map.TryAdd(source.Key,source))throw new InvalidOperationException($"Duplicate data source: {source.Key}.");
        }
        this.sources=map;
    }
    public IReadOnlyList<FieldDataSource> GetSources()=>sources.Values.OrderBy(source=>source.Key,StringComparer.Ordinal).ToArray();
    public void ValidateBindings(IEnumerable<ACLPlugins.UI.Definition.ClientMetaModel.EntityViewMeta> pages)
    {
        foreach(var page in pages)
        foreach(var property in page.Properties.Concat(page.ListProperties).Concat(page.DetailProperties).Concat(page.QueryProperties).Concat(page.ImportProperties))
        {
            var binding=property.Selection;if(binding==null)continue;
            var source=Get(binding.SourceKey);var definition=source.Describe();
            if(binding.Presentation is not ("Lookup" or "Dropdown" or "Cascader"))throw new InvalidOperationException("Unknown selection presentation.");
            if(binding.Presentation=="Cascader" && definition.Tree==null)throw new InvalidOperationException("Cascader requires a tree data source.");
            if(binding.ResultType!=null && binding.ResultType!=source.ResultType)throw new InvalidOperationException("Bound result type does not match registered source.");
            if(binding.Storage=="collection") {
                if(page.Children.Any(child=>string.Equals(child.PropertyName,property.PropertyName,StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("A collection cannot have both a selection field and a child table editor.");
                var valueType=source.ResultType.GetProperty(definition.ValueField)!.PropertyType;
                if(string.IsNullOrWhiteSpace(binding.MatchField) || binding.MatchType!=valueType)
                    throw new InvalidOperationException("Collection MatchBy must match the source value type.");
            }
            foreach(var mapping in binding.ParameterMappings) {
                var parameter=definition.Parameters.SingleOrDefault(parameter=>parameter.Name==mapping.Parameter)
                    ?? throw new InvalidOperationException($"Unknown parameter {mapping.Parameter} on {page.EntityName}.{property.PropertyName}.");
                if(mapping.ValueType!=parameter.Type)throw new InvalidOperationException($"Parameter type mismatch: {mapping.Parameter}.");
            }
            if(binding.MustBeLeaf && definition.Tree?.LeafField==null)throw new InvalidOperationException("Leaf-only selection requires authoritative tree leaf metadata.");
            if(binding.Storage=="scalar") {
                var actual=source.ResultType.GetProperty(definition.ValueField)!.PropertyType;
                if((Nullable.GetUnderlyingType(binding.TargetType!)??binding.TargetType)!=(Nullable.GetUnderlyingType(actual)??actual))
                    throw new InvalidOperationException($"Selection value type mismatch: {page.EntityName}.{property.PropertyName}.");
            }
            if(binding.Storage=="array") {
                var element=binding.TargetType?.GetElementType();
                var actual=source.ResultType.GetProperty(definition.ValueField)!.PropertyType;
                if(element==null || (Nullable.GetUnderlyingType(element)??element)!=(Nullable.GetUnderlyingType(actual)??actual))
                    throw new InvalidOperationException($"Selection array element type mismatch: {page.EntityName}.{property.PropertyName}.");
            }
            foreach(var parameter in definition.Parameters.Where(parameter=>parameter.Required))
                if(!binding.ParameterMappings.Any(mapping=>mapping.Parameter==parameter.Name && mapping.Required))throw new InvalidOperationException($"Required parameter {parameter.Name} must be bound as required.");
            if(binding.Multiple && binding.Storage=="scalar")throw new InvalidOperationException("Multiple selection requires array or delimited storage.");
            if(binding.Multiple && binding.FillMappings.Count>0)throw new InvalidOperationException("Scalar fill from multiple selections is not supported.");
        }
    }
    internal FieldDataSource Get(string key)=>sources.TryGetValue(key,out var source)?source:throw new NotFoundException(ACLPlugins.Abstractions.Localization.UiText.T("数据源不存在。"));
}

public sealed class DataSourceExecutor(DataSourceRegistry registry,IServiceProvider services)
{
    private async Task<FieldDataSource> AuthorizeAsync(string key)
    {
        var user=services.GetService<ICurrentUserService>();
        if(user==null || string.IsNullOrWhiteSpace(user.UserId))throw new UnauthenticatedException(ACLPlugins.Abstractions.Localization.UiText.T("请先登录。"));
        var source=registry.Get(key);
        if(!await user.HasPermissionAsync(source.PermissionCode))throw ForbiddenException.NoPermission(source.PermissionCode,source.Key);
        return source;
    }
    public async Task<DataSourceMetadata> GetDefinitionAsync(string key)
    {
        var source = await AuthorizeAsync(key);
        var meta = source.Describe();
        var culture = System.Globalization.CultureInfo.CurrentUICulture.Name;
        if (string.IsNullOrWhiteSpace(culture) ||
            string.Equals(culture, ACLPlugins.Abstractions.Localization.UiText.DefaultCulture, StringComparison.OrdinalIgnoreCase))
        {
            return meta;
        }

        var owner = source.GetType().Assembly;
        var title = ACLPlugins.Abstractions.Localization.UiText.T(owner, meta.Title);
        var cols = meta.Columns.Select(c => c with { Title = ACLPlugins.Abstractions.Localization.UiText.T(owner, c.Title) }).ToArray();
        var queries = meta.QueryProperties?.Select(q => new ACLPlugins.UI.Definition.ClientMetaModel.EntityPropertyMeta
        {
            PropertyName = q.PropertyName,
            Label = ACLPlugins.Abstractions.Localization.UiText.T(owner, q.Label),
            EditorType = q.EditorType,
            QueryOperator = q.QueryOperator,
            SearchOnEnter = q.SearchOnEnter,
            EnumOptions = q.EnumOptions
        }).ToArray();
        return meta with { Title = title, Columns = cols, QueryProperties = queries };
    }
    public async Task<DataSourceResponse> QueryAsync(string key,DataSourceRequest request)
    {
        var source=await AuthorizeAsync(key);
        ValidatedParameters parameters;
        try {
            ArgumentNullException.ThrowIfNull(request);request.Validate();
            parameters=source.ValidateParameters(request);
            DataSourceTableQuery.Validate(source.Describe(),source.ResultType,request);
            if(request.Purpose==QueryPurpose.SelectedValues) {
                var field=source.ResultType.GetProperty(source.Describe().ValueField)!;
                var type=Nullable.GetUnderlyingType(field.PropertyType) ?? field.PropertyType;
                foreach(var keyValue in request.SelectedKeys!) {
                    if(type==typeof(string)) continue;
                    object value=type==typeof(Guid)?Guid.Parse(keyValue):Convert.ChangeType(keyValue,type,System.Globalization.CultureInfo.InvariantCulture);
                    if(!string.Equals(Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture),keyValue,StringComparison.Ordinal))
                        throw new ArgumentException("Selection key is not in canonical format.");
                }
            }
        } catch(Exception error) when(error is ArgumentException or FormatException or OverflowException or InvalidCastException){throw new InvalidRequestException(ACLPlugins.Abstractions.Localization.UiText.T("数据源请求参数无效，请检查参数类型、分页和选中值。"));}
        return await source.ExecuteAsync(new DataSourceContext(services,request,parameters));
    }
}
public static class DataSourceServices
{
    public static IServiceCollection AddDataSources(this IServiceCollection services,Assembly assembly)
    {
        foreach(var type in assembly.GetTypes().Where(t=>t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters && typeof(FieldDataSource).IsAssignableFrom(t)))
            services.TryAddEnumerable(ServiceDescriptor.Singleton(typeof(FieldDataSource),type));
        services.TryAddSingleton<DataSourceRegistry>();services.TryAddScoped<DataSourceExecutor>();
        return services;
    }
}
