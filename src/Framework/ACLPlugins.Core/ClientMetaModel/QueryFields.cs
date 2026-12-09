using System.Linq.Expressions;
namespace ACLPlugins.UI.Definition.ClientMetaModel;

/// <summary>Query fields use the existing property metadata and editor rules without exposing page composition.</summary>
public sealed class QueryFields<TEntity>
{
    private readonly List<EntityPropertyMeta> properties=[];
    internal IReadOnlyList<EntityPropertyMeta> Properties=>properties;
    public PropertyBuilder<TEntity,TValue> BindProperty<TValue>(Expression<Func<TEntity,TValue>> expression)
    {
        var name=SelectionBuilder<TEntity,object>.FieldName(expression);
        var property=typeof(TEntity).GetProperties().Single(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase));
        var meta=properties.SingleOrDefault(p=>p.PropertyName==property.Name);
        if(meta==null) {
            meta=new(){PropertyName=property.Name,Label=property.Name};
            PropertyEditorInference.Apply(meta,typeof(TValue));
            properties.Add(meta);
        }
        return new(meta);
    }
}
