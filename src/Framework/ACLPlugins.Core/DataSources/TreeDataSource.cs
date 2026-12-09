namespace ACLPlugins.UI.Definition.DataSources;

internal static class TreeTopology
{
    public static IReadOnlyList<T> Visible<T>(IReadOnlyList<T> rows,Func<T,string> node,Func<T,string?> parent,Func<T,bool>? matches,int limit)
    {
        if(rows.Count>limit)throw new InvalidOperationException("Tree node limit exceeded; narrow the scope or use lazy loading.");
        var indexed=new Dictionary<string,T>(StringComparer.Ordinal);
        foreach(var row in rows){var key=node(row);if(string.IsNullOrWhiteSpace(key) || !indexed.TryAdd(key,row))throw new InvalidOperationException("Tree node keys must be nonempty and unique.");}
        var done=new HashSet<string>(StringComparer.Ordinal);
        foreach(var start in indexed.Keys){
            var path=new HashSet<string>(StringComparer.Ordinal);var current=start;
            while(indexed.TryGetValue(current,out var row) && !done.Contains(current)){
                if(!path.Add(current))throw new InvalidOperationException("Tree contains a cycle.");
                var next=parent(row);if(next==null || !indexed.ContainsKey(next))break;current=next;
            }
            done.UnionWith(path);
        }
        if(matches==null)return rows;
        var selected=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in rows.Where(matches)){
            var current=node(row);
            while(indexed.TryGetValue(current,out var ancestor) && selected.Add(current)){
                var next=parent(ancestor);if(next==null)break;current=next;
            }
        }
        return rows.Where(row=>selected.Contains(node(row))).ToArray();
    }
}

public abstract class TreeDataSource<TResult>:FieldDataSource<TResult> where TResult:class
{
    protected abstract string NodeField {get;}
    protected abstract string ParentField {get;}
    protected virtual string? LeafField=>null;
    protected virtual int MaxNodes=>5000;
    protected abstract Task<IReadOnlyList<TResult>> BuildTreeAsync(DataSourceContext context);
    protected override DataSourceTree? TreeDefinition=>new(NodeField,ParentField,LeafField);
    protected override bool ReturnsAllCandidates=>true;
    protected override bool SupportsColumnQuery=>true;
    protected virtual bool MatchesKeyword(TResult row,string keyword)
        => Convert.ToString(FieldAccessor(DisplayField)(row))?.Contains(keyword,StringComparison.OrdinalIgnoreCase)==true;
    protected sealed override async Task<DataSourceRows<TResult>> LoadRowsAsync(DataSourceContext context)
    {
        var rows=await BuildTreeAsync(context);
        var node=FieldAccessor(NodeField);var parent=FieldAccessor(ParentField);
        var filters=DataSourceTableQuery.Predicates<TResult>(context.Request,Describe().QueryProperties).Select(predicate=>predicate.Compile()).ToArray();
        var hasKeyword=context.HasKeyword(out var keyword);
        var visible=TreeTopology.Visible(rows,row=>Convert.ToString(node(row),System.Globalization.CultureInfo.InvariantCulture)??"",
            row=>Convert.ToString(parent(row),System.Globalization.CultureInfo.InvariantCulture),
            context.Purpose==QueryPurpose.Candidate && (hasKeyword || filters.Length>0)?row=>(!hasKeyword || MatchesKeyword(row,keyword)) && filters.All(filter=>filter(row)):null,MaxNodes);
        if(context.Request.SortField is {} sortField) {
            var order=DataSourceTableQuery.Order<TResult>(sortField).Compile();
            visible=(context.Request.SortOrder=="desc"?visible.OrderByDescending(order):visible.OrderBy(order)).ToArray();
        }
        if(context.Purpose==QueryPurpose.SelectedValues){
            var wanted=context.SelectedKeys<string>().ToHashSet(StringComparer.Ordinal);var value=FieldAccessor(ValueField);
            visible=visible.Where(row=>wanted.Contains(Convert.ToString(value(row),System.Globalization.CultureInfo.InvariantCulture)??"")).ToArray();
        }
        return new(visible,visible.Count);
    }
}
