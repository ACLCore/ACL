using ACL.SharedEntities;
using ACLPlugins.Security;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.DataSources;
namespace ACLPlugins.Core.Foundation.Taxonomy.Services;

[DataSource("TaxonomyTerm.Parent")]
public sealed class TaxonomyParentDataSource:TaxonomyIdDataSource
{
    protected override void DefineParameters(ParameterBuilder parameters)
    {
        parameters.Required<long>("taxonomyId");
        parameters.Optional<long>("currentId");
    }
    protected override async Task<IReadOnlyList<TaxonomyTermOption>> BuildTreeAsync(DataSourceContext context)
    {
        var taxonomyId=context.Require<long>("taxonomyId");
        var taxonomy=await context.QueryAsync<ACL.SharedEntities.Taxonomy>();
        if(!await taxonomy.Where(row=>row.Id==taxonomyId && row.IsEnabled && !row.IsDeleted).AnyAsync())return [];
        var query=(await context.QueryAsync<TaxonomyTerm>()).Where(row=>row.TaxonomyId==taxonomyId && row.IsEnabled && !row.IsDeleted);
        var rows=await query.OrderBy(row=>row.SortOrder).OrderBy(row=>row.Code).Take(MaxNodes+1)
            .Select(row=>new TaxonomyTermOption{Id=row.Id,ParentId=row.ParentId,Code=row.Code,Name=row.Name,IsLeaf=row.IsLeaf}).ToListAsync();
        if(rows.Count>MaxNodes)throw new InvalidOperationException("Tree node limit exceeded.");
        if(!context.TryGet<long>("currentId",out var currentId) || currentId<=0)return rows;
        var excluded=new HashSet<long>{currentId};
        var children=rows.ToLookup(row=>row.ParentId);
        var pending=new Queue<long>();pending.Enqueue(currentId);
        while(pending.TryDequeue(out var parent))foreach(var child in children[parent])if(excluded.Add(child.Id))pending.Enqueue(child.Id);
        return rows.Where(row=>!excluded.Contains(row.Id)).ToArray();
    }
}
