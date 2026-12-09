using SqlSugar;
namespace ACLPlugins.UI.Definition.DataSources;

public abstract class DataSource<TResult>:FieldDataSource<TResult> where TResult:class
{
    protected override bool SupportsColumnQuery=>true;
    protected abstract Task<ISugarQueryable<TResult>> BuildQueryAsync(DataSourceContext context);
    protected sealed override async Task<DataSourceRows<TResult>> LoadRowsAsync(DataSourceContext context)
    {
        var query=await BuildQueryAsync(context);var request=context.Request;
        // Explicit projection boundary: all generic filtering targets a real derived table.
        // Source ordering cannot remain inside a SQL Server derived table. Paging and
        // deterministic ordering belong to this outer query, after projection.
        if(query.QueryBuilder.Skip!=null || query.QueryBuilder.Take!=null)
            throw new InvalidOperationException("BuildQueryAsync must not apply paging; the data source runtime owns paging.");
        query.QueryBuilder.OrderByValue=null;
        query=query.MergeTable();
        if(request.Purpose==QueryPurpose.SelectedValues){
            var rows=await query.Where(DataSourceTableQuery.SelectedKeys<TResult>(ValueField,request.SelectedKeys!)).ToListAsync();
            return new(rows);
        }
        foreach(var predicate in DataSourceTableQuery.Predicates<TResult>(request,Describe().QueryProperties))query=query.Where(predicate);
        var sortField=request.SortField??ValueField;
        query=query.OrderBy(DataSourceTableQuery.Order<TResult>(sortField),request.SortOrder=="desc"?OrderByType.Desc:OrderByType.Asc);
        if(!string.Equals(sortField,ValueField,StringComparison.OrdinalIgnoreCase))query=query.OrderBy(DataSourceTableQuery.Order<TResult>(ValueField));
        RefAsync<int> count=0;
        var page=await query.ToPageListAsync(request.PageIndex??1,request.PageSize??20,count);
        return new(page,count.Value);
    }
}
