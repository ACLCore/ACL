using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using ACLPlugins.UI.Definition.ClientMetaModel;
namespace ACLPlugins.UI.Definition.DataSources;

internal static class DataSourceTableQuery
{
    private static PropertyInfo Property(Type type,string name)=>type.GetProperty(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.IgnoreCase)
        ?? throw new ArgumentException("Unknown table field.");
    private static object? Value(Type declared,string text) {
        var type=Nullable.GetUnderlyingType(declared)??declared;
        if(type==typeof(string))return text;
        if(text.Length==0 && Nullable.GetUnderlyingType(declared)!=null)return null;
        if(type==typeof(Guid))return Guid.Parse(text);
        if(type.IsEnum)return Enum.Parse(type,text);
        return Convert.ChangeType(text,type,CultureInfo.InvariantCulture);
    }
    private static (EntityPropertyMeta Field,QueryOperatorType Operator) QueryField(IReadOnlyList<EntityPropertyMeta>? fields,string key) {
        var field=fields?.SingleOrDefault(field=>field.PropertyName==key);
        if(field!=null)return (field,field.QueryOperator);
        var suffix=key.EndsWith("_start",StringComparison.Ordinal)?"_start":key.EndsWith("_end",StringComparison.Ordinal)?"_end":null;
        field=suffix==null?null:fields?.SingleOrDefault(field=>field.PropertyName==key[..^suffix.Length] && field.EditorType is "DateRange" or "DateTimeRange");
        if(field==null)throw new ArgumentException("Query field is not declared.");
        return (field,suffix=="_start"?QueryOperatorType.GreaterThanOrEqual:QueryOperatorType.LessThanOrEqual);
    }
    public static void Validate(DataSourceMetadata definition,Type type,DataSourceRequest request) {
        if(request.SortField==null && request.ColumnFilters.Count==0 && request.QueryValues.Count==0)return;
        if(!definition.SupportsColumnQuery)throw new ArgumentException("Source does not support column queries.");
        var allowed=definition.Columns.Select(column=>column.Field).ToHashSet(StringComparer.Ordinal);
        foreach(var field in request.ColumnFilters.Keys.Concat(request.SortField==null?[]:new[]{request.SortField}))
            if(!allowed.Contains(field))throw new ArgumentException("Table field is not declared.");
        foreach(var pair in request.QueryValues) {
            var (field,op)=QueryField(definition.QueryProperties,pair.Key);var property=Property(type,field.PropertyName);
            if(op==QueryOperatorType.In){foreach(var part in pair.Value.Split(',',StringSplitOptions.TrimEntries))_=Value(property.PropertyType,part);}
            else _=Value(property.PropertyType,pair.Value);
        }
        foreach(var filter in request.ColumnFilters)foreach(var value in filter.Value)_=Value(Property(type,filter.Key).PropertyType,value);
    }
    private static Expression Constant(Type type,string text) {
        var value=Value(type,text);return value==null?Expression.Constant(null,type):Expression.Convert(Expression.Constant(value),type);
    }
    private static Expression Comparison(MemberExpression member,QueryOperatorType op,string text) {
        if(op is QueryOperatorType.Like or QueryOperatorType.StartsWith or QueryOperatorType.EndsWith) {
            var method=op==QueryOperatorType.Like?nameof(string.Contains):op==QueryOperatorType.StartsWith?nameof(string.StartsWith):nameof(string.EndsWith);
            return Expression.AndAlso(Expression.NotEqual(member,Expression.Constant(null,typeof(string))),Expression.Call(member,method,null,Expression.Constant(text)));
        }
        if(op==QueryOperatorType.In)return text.Split(',',StringSplitOptions.TrimEntries).Select(part=>Expression.Equal(member,Constant(member.Type,part))).Aggregate<Expression>((left,right)=>Expression.OrElse(left,right));
        var kind=op switch {
            QueryOperatorType.Equal=>ExpressionType.Equal,QueryOperatorType.NotEqual=>ExpressionType.NotEqual,
            QueryOperatorType.GreaterThan=>ExpressionType.GreaterThan,QueryOperatorType.GreaterThanOrEqual=>ExpressionType.GreaterThanOrEqual,
            QueryOperatorType.LessThan=>ExpressionType.LessThan,QueryOperatorType.LessThanOrEqual=>ExpressionType.LessThanOrEqual,
            _=>throw new ArgumentException("Unknown query operator.")};
        return Expression.MakeBinary(kind,member,Constant(member.Type,text));
    }
    public static IEnumerable<Expression<Func<T,bool>>> Predicates<T>(DataSourceRequest request,IReadOnlyList<EntityPropertyMeta>? fields=null) {
        foreach(var pair in request.QueryValues) {
            var (field,op)=QueryField(fields,pair.Key);var row=Expression.Parameter(typeof(T),"row");var member=Expression.Property(row,Property(typeof(T),field.PropertyName));
            yield return Expression.Lambda<Func<T,bool>>(Comparison(member,op,pair.Value),row);
        }
        foreach(var filter in request.ColumnFilters.Where(pair=>pair.Value.Count>0)) {
            var row=Expression.Parameter(typeof(T),"row");var member=Expression.Property(row,Property(typeof(T),filter.Key));Expression? body=null;
            foreach(var text in filter.Value) {
                Expression equal=Expression.Equal(member,Constant(member.Type,text));
                if(member.Type==typeof(string) && text.Length==0)equal=Expression.OrElse(equal,Expression.Equal(member,Expression.Constant(null,typeof(string))));
                body=body==null?equal:Expression.OrElse(body,equal);
            }
            yield return Expression.Lambda<Func<T,bool>>(body!,row);
        }
    }
    public static Expression<Func<T,bool>> SelectedKeys<T>(string field,IReadOnlyList<string> keys) {
        var row=Expression.Parameter(typeof(T),"row");
        var property=Property(typeof(T),field);
        var values=Array.CreateInstance(property.PropertyType,keys.Count);
        for(var i=0;i<keys.Count;i++)values.SetValue(Value(property.PropertyType,keys[i]),i);
        var contains=Expression.Call(typeof(Enumerable),nameof(Enumerable.Contains),new[]{property.PropertyType},
            Expression.Constant(values),Expression.Property(row,property));
        return Expression.Lambda<Func<T,bool>>(contains,row);
    }
    public static Expression<Func<T,object>> Order<T>(string field) {
        var row=Expression.Parameter(typeof(T),"row");return Expression.Lambda<Func<T,object>>(Expression.Convert(Expression.Property(row,Property(typeof(T),field)),typeof(object)),row);
    }
}
