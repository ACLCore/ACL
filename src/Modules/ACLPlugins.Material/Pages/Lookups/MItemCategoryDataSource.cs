using ACL.SharedEntities;
using ACLPlugins.Security;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.DataSources;

namespace ACLPlugins.Material.Services;

[DataSource("MItemCategory")]
public sealed class MItemCategoryDataSource : TreeDataSource<MItemCategoryOption>
{
    public override string Title => "选择物料分类";
    public override string ValueField => nameof(MItemCategoryOption.Id);
    public override string DisplayField => nameof(MItemCategoryOption.Name);
    protected override string NodeField => nameof(MItemCategoryOption.Id);
    protected override string ParentField => nameof(MItemCategoryOption.ParentId);
    protected override string LeafField => nameof(MItemCategoryOption.IsLeaf);
    protected override void DefineParameters(ParameterBuilder parameters) { parameters.Optional<MItemType>("itemType"); parameters.Optional<long>("currentId"); }
    protected override void BuildColumns(DataSourceColumns<MItemCategoryOption> columns)
    {
        columns.Add(row => row.Code).Header("分类编码").Width(140);
        columns.Add(row => row.Name).Header("分类名称");
        columns.Add(row => row.ItemType).Header("适用类型").Width(100);
    }
    protected override bool MatchesKeyword(MItemCategoryOption row, string keyword)
        => row.Code.Contains(keyword, StringComparison.OrdinalIgnoreCase) || row.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    protected override async Task<IReadOnlyList<MItemCategoryOption>> BuildTreeAsync(DataSourceContext context)
    {
        var query = (await context.QueryAsync<MItemCategory>()).Where(row => row.IsEnabled && !row.IsDeleted);
        if (context.TryGet<MItemType>("itemType", out var type))
            query = query.Where(row => row.ItemType == null || row.ItemType == type);
        var rows = await query.OrderBy(row => row.SortOrder).OrderBy(row => row.Code).Take(MaxNodes + 1)
            .Select(row => new MItemCategoryOption {
                Id = row.Id, ParentId = row.ParentId, Code = row.Code, Name = row.Name, ItemType = row.ItemType, IsLeaf = row.IsLeaf
            }).ToListAsync();
        if (rows.Count > MaxNodes) throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("物料分类超过树节点上限，请缩小范围。");
        if (!context.TryGet<long>("currentId", out var currentId) || currentId <= 0) return rows;
        var excluded = new HashSet<long> { currentId };
        var pending = new Queue<long>(); pending.Enqueue(currentId);
        var children = rows.ToLookup(row => row.ParentId);
        while (pending.TryDequeue(out var parent))
            foreach (var child in children[parent]) if (excluded.Add(child.Id)) pending.Enqueue(child.Id);
        return rows.Where(row => !excluded.Contains(row.Id)).ToArray();
    }
}
