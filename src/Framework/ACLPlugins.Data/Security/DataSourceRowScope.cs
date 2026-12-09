using ACLPlugins.UI.Definition.DataSources;
using System;
using System.Threading.Tasks;

using SqlSugar;

namespace ACLPlugins.Data.Security
{
    public sealed class DataSourceRowScope : IDataSourceRowScope
    {
        public Task<ISugarQueryable<T>> ApplyAsync<T>(ISugarQueryable<T> query, IServiceProvider provider) where T : class, new()
            => EntityRowFilters.ApplyAsync(query, provider);
    }
}
