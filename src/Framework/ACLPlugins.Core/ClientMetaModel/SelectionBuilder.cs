using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using ACLPlugins.UI.Definition.DataSources;
namespace ACLPlugins.UI.Definition.ClientMetaModel;

public sealed record SelectionParameterMapping(string Parameter,string Field,bool Required,string? ValueType=null,object? Value=null);
public sealed record SelectionFillMapping(string Source,string Target,object? ClearValue=null);
public sealed class SelectionBindingMetadata
{
    [System.Text.Json.Serialization.JsonIgnore]
    public Type? TargetType { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Type? ResultType { get; set; }
    public string TargetField { get; set; }="";
    public string? MatchField { get; set; }
    public string? DisplayField { get; set; }
    public string? ParentField { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Type? ChildType { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Type? MatchType { get; set; }
    public string SourceKey { get; set; }="";
    public string Presentation { get; set; }="Lookup";
    public string Storage { get; set; }="scalar";
    public string Separator { get; set; }=",";
    public bool Multiple { get; set; }
    public bool MustBeLeaf { get; set; }
    public List<SelectionParameterMapping> ParameterMappings { get; set; }=[];
    public List<SelectionFillMapping> FillMappings { get; set; }=[];
    public SelectionBindingMetadata Clone()=>new(){TargetField=TargetField,MatchField=MatchField,DisplayField=DisplayField,ParentField=ParentField,ChildType=ChildType,MatchType=MatchType,TargetType=TargetType,ResultType=ResultType,Presentation=Presentation,SourceKey=SourceKey,Storage=Storage,Separator=Separator,Multiple=Multiple,MustBeLeaf=MustBeLeaf,ParameterMappings=[..ParameterMappings],FillMappings=[..FillMappings]};
}
public sealed class SelectionBuilder<THost,TValue>
{
    private readonly EntityPropertyMeta property;
    internal SelectionBindingMetadata Binding=>property.Selection!;
    internal SelectionBuilder(EntityPropertyMeta property,string sourceKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        this.property=property;
        property.Selection=new(){TargetField=JsonNamingPolicy.CamelCase.ConvertName(property.PropertyName),TargetType=typeof(TValue),SourceKey=sourceKey,Storage=typeof(TValue).IsArray?"array":"scalar",Multiple=typeof(TValue).IsArray};
        SelectionCollectionBinding.Configure(typeof(THost),typeof(TValue),property);
        property.IsSortable = Binding.Storage != "collection" && property.IsSortable;
        property.EditorType="Selection";
    }
    internal SelectionBuilder(EntityPropertyMeta property,Type sourceType)
        : this(property,sourceType.GetCustomAttribute<DataSourceAttribute>(false)?.Key
            ?? throw new InvalidOperationException("Data source identity is required."))
    {
        Type? resultSource=sourceType;
        while(resultSource!=null && !(resultSource.IsGenericType && resultSource.GetGenericTypeDefinition()==typeof(FieldDataSource<>)))
            resultSource=resultSource.BaseType;
        Binding.ResultType=resultSource?.GetGenericArguments()[0]
            ?? throw new InvalidOperationException("Data source must declare a result type.");
    }
    public SelectionBuilder<THost,TValue> AsLookup(){Binding.Presentation="Lookup";return this;}
    public SelectionBuilder<THost,TValue> AsCascader(){Binding.Presentation="Cascader";return this;}
    public SelectionBuilder<THost,TValue> AsDropdown(){Binding.Presentation="Dropdown";return this;}
    public SelectionBuilder<THost,TValue> Required(){property.IsRequired=true;return this;}
    public SelectionBuilder<THost,TValue> Readonly(){property.IsReadonly=true;return this;}
    public SelectionBuilder<THost,TValue> Info(string text){property.Info=text;return this;}
    public SelectionBuilder<THost,TValue> MustBeLeaf(){Binding.MustBeLeaf=true;return this;}
    public SelectionBuilder<THost,TValue> Multiple(){Binding.Multiple=true;return this;}
    public SelectionBuilder<THost,TValue> StoreAsDelimitedText(string separator)
    {
        if(typeof(TValue)!=typeof(string) || string.IsNullOrEmpty(separator))throw new ArgumentException("Delimited storage requires a string property and a separator.");
        Binding.Storage="delimited";Binding.Separator=separator;Binding.Multiple=true;return this;
    }
    public SelectionBuilder<THost,TValue> Parameter<TField>(string name,Expression<Func<THost,TField>> field,bool required=true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if(Binding.ParameterMappings.Any(mapping=>mapping.Parameter==name))throw new ArgumentException("Duplicate parameter mapping.");
        Binding.ParameterMappings.Add(new(name,FieldName(field),required,(Nullable.GetUnderlyingType(typeof(TField))??typeof(TField)).Name));return this;
    }
    public SelectionBuilder<THost,TValue> Parameter<TParameter>(string name,TParameter value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var type=Nullable.GetUnderlyingType(typeof(TParameter))??typeof(TParameter);
        if(!type.IsEnum && type!=typeof(string) && type!=typeof(long) && type!=typeof(int) && type!=typeof(bool) && type!=typeof(decimal) && type!=typeof(Guid))
            throw new ArgumentException("Unsupported constant parameter type.");
        if(value is null || value is string text && string.IsNullOrWhiteSpace(text))throw new ArgumentException("Constant parameter must have a value.");
        if(type.IsEnum && !Enum.IsDefined(type,value))throw new ArgumentException("Undefined enum parameter value.");
        if(Binding.ParameterMappings.Any(mapping=>mapping.Parameter==name))throw new ArgumentException("Duplicate parameter mapping.");
        Binding.ParameterMappings.Add(new(name,"",true,type.Name,value));return this;
    }
    /// <summary>Optional preloaded display summary; the selected value still belongs to the bound property.</summary>
    public SelectionBuilder<THost,TValue> DisplayFrom(Expression<Func<THost,string>> field)
    {
        Binding.DisplayField=FieldName(field);return this;
    }
    public SelectionBuilder<THost,TValue> Fill<TRow>(Action<SelectionFillBuilder<THost,TRow>> configure)
    {
        if(Binding.ResultType!=null && typeof(TRow)!=Binding.ResultType)throw new InvalidOperationException("Fill result type does not match data source.");
        Binding.ResultType=typeof(TRow);
        configure(new(Binding));return this;
    }
    internal static string FieldName<T,TField>(Expression<Func<T,TField>> expression)
    {
        Expression body=expression.Body;
        if(body is UnaryExpression {NodeType:ExpressionType.Convert} convert && Nullable.GetUnderlyingType(convert.Type)==convert.Operand.Type)
            body=convert.Operand;
        if(body is not MemberExpression {Member:PropertyInfo property} member || member.Expression!=expression.Parameters[0])
            throw new ArgumentException("Use a direct property expression.");
        return JsonNamingPolicy.CamelCase.ConvertName(property.Name);
    }
}
public sealed class SelectionFillBuilder<THost,TRow>(SelectionBindingMetadata binding)
{
    public SelectionFillBuilder<THost,TRow> Set<TField>(Expression<Func<THost,TField>> target,Expression<Func<TRow,TField>> source)
    {
        if(target.Body is not MemberExpression {Member:PropertyInfo {SetMethod.IsPublic:true}})throw new ArgumentException("Fill target must be writable.");
        var destination=SelectionBuilder<THost,object>.FieldName(target);
        if(binding.FillMappings.Any(mapping=>mapping.Target==destination))throw new ArgumentException("Duplicate fill target.");
        binding.FillMappings.Add(new(SelectionBuilder<THost,object>.FieldName(source),destination,default(TField)));return this;
    }
}
