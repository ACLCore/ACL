using ACLPlugins.Abstractions.Routing;
using ACLPlugins.UI.Definition.DataSources;
namespace ACLPlugins.Core.Foundation.MetadataEngine.Controllers;

[ApiRoute(BasePath="/api/data-sources/{key}",Name="DataSources",Description="统一数据源")]
public sealed class DataSourceController:ApiEndpoint
{
    private DataSourceExecutor Executor=>FindService<DataSourceExecutor>() ?? throw new InvalidOperationException("DataSourceExecutor 未注册。");
    [ApiFunction(Route="/definition",Method="GET",CheckPermission=false)]
    public async Task<ApiResponse<object>> GetDefinition(string key)=>Ok<object>(await Executor.GetDefinitionAsync(key));
    [ApiFunction(Route="/query",Method="POST",CheckPermission=false)]
    public async Task<ApiResponse<object>> Query(string key,DataSourceRequest request)=>Ok<object>(await Executor.QueryAsync(key,request));
}
