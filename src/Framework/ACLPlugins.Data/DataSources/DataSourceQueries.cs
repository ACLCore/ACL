using ACLPlugins.Core.Framework;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
namespace ACLPlugins.UI.Definition.DataSources;

public static class DataSourceQueries
{
    public static async Task<ISugarQueryable<T>> QueryAsync<T>(this DataSourceContext context) where T:class,new()
    {
        var services=context.Services;
        var db=services.GetRequiredService<ISqlSugarClient>();
        var database=Attribute.GetCustomAttribute(typeof(T),typeof(DatabaseAttribute)) as DatabaseAttribute;
        if(database!=null) db=db.AsTenant().GetConnection(database.ConfigId);
        return await services.GetRequiredService<IDataSourceRowScope>().ApplyAsync(db.Queryable<T>(),services);
    }
}
