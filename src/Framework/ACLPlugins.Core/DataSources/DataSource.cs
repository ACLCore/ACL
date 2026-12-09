using System.Globalization;
using System.Reflection;
using System.Linq.Expressions;
using ACLPlugins.Core.Framework;
using ACLPlugins.UI.Definition.ClientMetaModel;
namespace ACLPlugins.UI.Definition.DataSources;

public sealed record DataSourceRows<TResult>(IReadOnlyList<TResult> Items,int? Total=null);
public abstract class FieldDataSource
{
    public virtual string Key => GetType().GetCustomAttribute<DataSourceAttribute>(false)?.Key ?? throw new InvalidOperationException("Data source identity is required.");
    // Resource segments cannot contain dots: the permission parser reads the final two segments as resource/action.
    public string PermissionCode => ACLPlugins.Security.PermissionCodes.ForLookup(
        ACLPlugins.Security.PermissionCodes.ModuleFromAssembly(GetType().Assembly),
        Uri.EscapeDataString(Key).Replace(".","%2E",StringComparison.Ordinal),"Select");
    public virtual string Title=>Key;
    internal abstract Type ResultType { get; }
    internal abstract DataSourceMetadata Describe();
    internal abstract ValidatedParameters ValidateParameters(DataSourceRequest request);
    internal abstract Task<DataSourceResponse> ExecuteAsync(DataSourceContext context);
}

/// <summary>Result contract shared by SQL, directory and external-service sources.</summary>
public abstract class FieldDataSource<TResult>:FieldDataSource where TResult:class
{
    public abstract string ValueField { get; }
    public abstract string DisplayField { get; }
    protected virtual void DefineParameters(ParameterBuilder parameters) { }
    protected abstract void BuildColumns(DataSourceColumns<TResult> columns);
    protected virtual void BuildSearchFields(QueryFields<TResult> query) { }
    protected abstract Task<DataSourceRows<TResult>> LoadRowsAsync(DataSourceContext context);
    protected virtual bool IsSelectable(TResult row)=>true;
    protected virtual DataSourceTree? TreeDefinition=>null;
    protected virtual bool ReturnsAllCandidates=>false;
    protected virtual bool SupportsColumnQuery=>false;
    internal override Type ResultType=>typeof(TResult);
    private readonly Lazy<DataSourceMetadata> definition;
    private ParameterBuilder parameters = null!;
    private IReadOnlyDictionary<string,Func<TResult,object?>> accessors=null!;
    protected Func<TResult,object?> FieldAccessor(string field) { _=Describe();return accessors[field]; }
    private static Func<TResult,object?> CompileAccessor(PropertyInfo property) {
        var row=Expression.Parameter(typeof(TResult),"row");
        return Expression.Lambda<Func<TResult,object?>>(Expression.Convert(Expression.Property(row,property),typeof(object)),row).Compile();
    }
    protected FieldDataSource() { definition = new(CompileDefinition); }
    private static PropertyInfo Property(string name)=>typeof(TResult).GetProperty(name) is {GetMethod.IsPublic:true} p && p.GetIndexParameters().Length==0
        ? p : throw new InvalidOperationException($"Invalid result field: {name}.");
    internal override DataSourceMetadata Describe() => definition.Value;
    private DataSourceMetadata CompileDefinition()
    {
        if(typeof(ManagedEntity).IsAssignableFrom(typeof(TResult)))throw new InvalidOperationException("Return a public DTO, not a managed entity.");
        accessors=typeof(TResult).GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Where(property=>property.GetMethod?.IsPublic==true && property.GetIndexParameters().Length==0)
            .ToDictionary(property=>property.Name,CompileAccessor,StringComparer.OrdinalIgnoreCase);
        var value=Property(ValueField);_=Property(DisplayField);
        var type=Nullable.GetUnderlyingType(value.PropertyType)??value.PropertyType;
        if(type!=typeof(string) && type!=typeof(int) && type!=typeof(long) && type!=typeof(Guid))throw new InvalidOperationException("Unsupported value field type.");
        var builder=new DataSourceColumns<TResult>();BuildColumns(builder);
        var columns=builder.Build();
        var query=new QueryFields<TResult>();BuildSearchFields(query);
        foreach(var field in query.Properties) {
            var resultProperty=Property(field.PropertyName);
            field.PropertyName=System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(field.PropertyName);
            if(field.QueryOperator is QueryOperatorType.Like or QueryOperatorType.StartsWith or QueryOperatorType.EndsWith && resultProperty.PropertyType!=typeof(string))throw new InvalidOperationException("Text search requires a string field.");
        }
        parameters=new ParameterBuilder();DefineParameters(parameters);
        if(TreeDefinition is {} tree){_=Property(tree.NodeField);_=Property(tree.ParentField);if(tree.LeafField!=null && Property(tree.LeafField).PropertyType!=typeof(bool))throw new InvalidOperationException("Leaf field must be Boolean.");}
        return new(Key,Title,ValueField,DisplayField,columns,parameters.Describe(),TreeDefinition,SupportsColumnQuery,query.Properties);
    }
    internal override ValidatedParameters ValidateParameters(DataSourceRequest request)
    {_=Describe();return parameters.Validate(request.Parameters);}
    internal sealed override async Task<DataSourceResponse> ExecuteAsync(DataSourceContext context)
    {
        var request=context.Request;
        if(request.Purpose==QueryPurpose.SelectedValues && request.SelectedKeys!.Count==0)return new([],[]);
        var page=await LoadRowsAsync(context);
        var value=FieldAccessor(ValueField);var display=FieldAccessor(DisplayField);
        var items=page.Items.Select(row=>new DataSourceItem(
            Convert.ToString(value(row),CultureInfo.InvariantCulture)??"",
            Convert.ToString(display(row),CultureInfo.InvariantCulture)??"",row,IsSelectable(row))).ToArray();
        if(Describe().Tree is {} tree){
            var node=FieldAccessor(tree.NodeField);var parent=FieldAccessor(tree.ParentField);var leaf=tree.LeafField==null?null:FieldAccessor(tree.LeafField);
            items=items.Select(item=>item with {NodeKey=Convert.ToString(node((TResult)item.Data),CultureInfo.InvariantCulture),ParentNodeKey=Convert.ToString(parent((TResult)item.Data),CultureInfo.InvariantCulture),IsLeaf=leaf==null?null:(bool)leaf((TResult)item.Data)!}).ToArray();
            var visibleIds=items.Select(item=>item.NodeKey).ToHashSet(StringComparer.Ordinal);
            items=items.Select(item=>visibleIds.Contains(item.ParentNodeKey)?item:item with{ParentNodeKey=null}).ToArray();
        }
        if(items.Any(item=>string.IsNullOrWhiteSpace(item.Key)) || items.Select(item=>item.Key).Distinct(StringComparer.Ordinal).Count()!=items.Length)
            throw new InvalidOperationException("Selection keys must be nonempty and unique.");
        if(request.Purpose==QueryPurpose.Candidate){
            if(page.Total==null || page.Total<0 || (!ReturnsAllCandidates && items.Length>(request.PageSize??20)) || page.Total<items.Length)throw new InvalidOperationException("Invalid candidate page.");
            return new(items,[],page.Total,ReturnsAllCandidates?null:request.PageIndex??1,ReturnsAllCandidates?null:request.PageSize??20,ReturnsAllCandidates);
        }
        var wanted=request.SelectedKeys!.Distinct(StringComparer.Ordinal).ToArray();
        var lookup=items.ToDictionary(item=>item.Key,StringComparer.Ordinal);
        if(lookup.Keys.Except(wanted,StringComparer.Ordinal).Any())throw new InvalidOperationException("Resolve returned unrequested keys.");
        return new(wanted.Where(lookup.ContainsKey).Select(key=>lookup[key]).ToArray(),wanted.Where(key=>!lookup.ContainsKey(key)).ToArray());
    }
}
