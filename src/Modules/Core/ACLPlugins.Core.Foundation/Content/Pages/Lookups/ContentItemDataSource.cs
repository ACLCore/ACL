using ACLPlugins.Content;
using ACLPlugins.Security;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.DataSources;
namespace ACLPlugins.Core.Foundation.Content.Services;

[DataSource("ContentItem")]
public sealed class ContentItemDataSource : FieldDataSource<ContentItemOption>
{
    public override string Title => "选择内容项";
    public override string ValueField => nameof(ContentItemOption.Code);
    public override string DisplayField => nameof(ContentItemOption.Name);
    protected override void DefineParameters(ParameterBuilder parameters) => parameters.Optional<string>("types");
    protected override void BuildColumns(DataSourceColumns<ContentItemOption> columns)
    {
        columns.Add(row => row.Code).Header("编码").Width(180);
        columns.Add(row => row.Name).Header("名称");
        columns.Add(row => row.ContentType).Header("类型").Width(140);
    }
    protected override async Task<DataSourceRows<ContentItemOption>> LoadRowsAsync(DataSourceContext context)
    {
        var types = context.TryGet<string>("types", out var names)
            ? names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToArray() : [];
        if (types.Length > 32) throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("内容类型数量超过上限。");
        var content = context.GetRequiredService<IContentManager>();
        var rows = new List<ContentItemOption>();
        foreach (var type in types)
        {
            // 内容管理器负责当前组织和企业的可见范围。同编码优先采用当前组织版本。
            var effective = (await content.ListAsync(type)).GroupBy(item => item.Code, StringComparer.Ordinal)
                .Select(group => group.OrderByDescending(item => !ACLPlugins.Data.IHasOrg.IsGlobal(item.OrgId))
                    .ThenByDescending(item => !ACLPlugins.Data.IHasOrg.IsGlobal(item.EnterpriseId)).First());
            foreach (var item in effective.Where(item => !string.IsNullOrWhiteSpace(item.Code)))
                rows.Add(new() {
                    Code = types.Length > 1 ? type + "/" + item.Code : item.Code,
                    Name = string.IsNullOrWhiteSpace(item.Name) ? item.Code : item.Name, ContentType = type
                });
        }
        IEnumerable<ContentItemOption> filtered = rows;
        if (context.Purpose == QueryPurpose.SelectedValues)
        {
            var keys = context.SelectedKeys<string>().ToHashSet(StringComparer.Ordinal);
            return new(rows.Where(row => keys.Contains(row.Code)).ToArray());
        }
        if (context.HasKeyword(out var keyword))
            filtered = filtered.Where(row => row.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) || row.Code.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        var all = filtered.OrderBy(row => row.ContentType, StringComparer.Ordinal).ThenBy(row => row.Code, StringComparer.Ordinal).ToArray();
        return new(all.Skip((context.PageIndex - 1) * context.PageSize).Take(context.PageSize).ToArray(), all.Length);
    }
}
