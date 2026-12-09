using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
namespace ACLPlugins.UI.Definition.DataSources;

/// <summary>Only display columns. This type has no page, editor, command or persistence configuration.</summary>
public sealed class DataSourceColumns<TResult>
{
    private readonly List<Column> columns=[];
    public Column Add<TValue>(Expression<Func<TResult,TValue>> field)
    {
        if(field.Body is not MemberExpression {Member:PropertyInfo property} member || member.Expression!=field.Parameters[0]
            || property.GetMethod?.IsPublic!=true || property.GetIndexParameters().Length!=0)
            throw new ArgumentException("Use a readable direct result property.");
        var name=JsonNamingPolicy.CamelCase.ConvertName(property.Name);
        if(columns.Any(column=>column.Field==name))throw new InvalidOperationException($"Duplicate data source column: {name}.");
        var column=new Column(name,property.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? property.Name);
        columns.Add(column);return column;
    }
    internal IReadOnlyList<DataSourceColumn> Build()=>columns.Select(column=>column.Metadata()).ToArray();
    public sealed class Column
    {
        internal string Field {get;}
        private string title;
        private int? width;
        internal Column(string field,string title){Field=field;this.title=title;}
        public Column Header(string title){ArgumentException.ThrowIfNullOrWhiteSpace(title);this.title=title;return this;}
        public Column Width(int width){if(width<=0)throw new ArgumentOutOfRangeException(nameof(width));this.width=width;return this;}
        internal DataSourceColumn Metadata()=>new(Field,title,width);
    }
}
