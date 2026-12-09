using ACL.SharedEntities;
using ACLPlugins.Security;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.DataSources;
namespace ACLPlugins.Core.Foundation.Taxonomy.Services;

[DataSource("TaxonomyTerm.ById")]
public class TaxonomyIdDataSource:TreeDataSource<TaxonomyTermOption>
{
    public override string Title=>"选择分类节点";
    public override string ValueField=>nameof(TaxonomyTermOption.Id);
    public override string DisplayField=>nameof(TaxonomyTermOption.Name);
    protected override string NodeField=>nameof(TaxonomyTermOption.Id);
    protected override string ParentField=>nameof(TaxonomyTermOption.ParentId);
    protected override string LeafField=>nameof(TaxonomyTermOption.IsLeaf);
    protected override void DefineParameters(ParameterBuilder parameters)=>parameters.Required<string>("taxonomyCode");
    protected override void BuildColumns(DataSourceColumns<TaxonomyTermOption> columns)
    {
        columns.Add(row=>row.Name).Header("名称");
        columns.Add(row=>row.Code).Header("编码").Width(150);
    }
    protected override async Task<IReadOnlyList<TaxonomyTermOption>> BuildTreeAsync(DataSourceContext context)
    {
        var code=context.Require<string>("taxonomyCode");
        var taxonomies=await context.QueryAsync<ACL.SharedEntities.Taxonomy>();
        var ids=await taxonomies.Where(row=>row.Code==code && row.IsEnabled && !row.IsDeleted).Select(row=>row.Id).Take(2).ToListAsync();
        if(ids.Count==0)return [];
        if(ids.Count!=1)throw new InvalidOperationException("Taxonomy code must be unique.");
        var taxonomyId=ids[0];
        var query=(await context.QueryAsync<TaxonomyTerm>()).Where(row=>row.TaxonomyId==taxonomyId && row.IsEnabled && !row.IsDeleted);
        // Load the bounded, visible tree so keyword pruning retains only authorized ancestors.
        return await query.OrderBy(row=>row.SortOrder).OrderBy(row=>row.Code)
            .Select(row=>new TaxonomyTermOption {Id=row.Id,ParentId=row.ParentId,Code=row.Code,Name=row.Name,IsLeaf=row.IsLeaf}).ToListAsync();
    }
    protected override bool MatchesKeyword(TaxonomyTermOption row,string keyword)
        =>row.Code.Contains(keyword,StringComparison.OrdinalIgnoreCase) || row.Name.Contains(keyword,StringComparison.OrdinalIgnoreCase);
}
[DataSource("TaxonomyTerm.ByCode")]
public sealed class TaxonomyCodeDataSource:TaxonomyIdDataSource
{
    public override string ValueField=>nameof(TaxonomyTermOption.Code);
}
