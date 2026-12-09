using System.Linq.Expressions;
using ACLPlugins.Core.Framework;
namespace ACLPlugins.UI.Definition.ClientMetaModel;

public static class SelectionCollectionBinding
{
    /// <summary>The source value identifies a child. Retained children keep their identity and other fields.</summary>
    public static SelectionBuilder<THost,List<TChild>> MatchBy<THost,TChild,TKey>(
        this SelectionBuilder<THost,List<TChild>> builder,Expression<Func<TChild,TKey>> field)
    {
        if(builder.Binding.Storage!="collection")throw new InvalidOperationException("MatchBy requires a registered aggregate collection.");
        var name=SelectionBuilder<THost,object>.FieldName(field);
        var property=typeof(TChild).GetProperties().Single(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase));
        if(property.SetMethod?.IsPublic!=true)throw new InvalidOperationException("MatchBy must select a writable child property.");
        builder.Binding.MatchField=name;
        builder.Binding.MatchType=typeof(TKey);
        return builder;
    }

    internal static void Configure(Type host,Type target,EntityPropertyMeta property)
    {
        if(!target.IsGenericType || target.GetGenericTypeDefinition()!=typeof(List<>))return;
        var binding=property.Selection!;
        var list=ManagedPropertyRepository.Instance.GetProperties(host).OfType<IListProperty>()
            .SingleOrDefault(p=>p.Name==property.PropertyName);
        var child=target.GetGenericArguments()[0];
        if(list is not {IsAggregate:true} || list.ListEntityType!=child)
            throw new InvalidOperationException($"Selection target must be a registered aggregate List: {host.Name}.{property.PropertyName}.");
        var parents=ManagedPropertyRepository.Instance.GetProperties(child).OfType<IRefEntityProperty>()
            .Where(p=>p.RefIdProperty.ReferenceType==ReferenceType.Parent).ToArray();
        if(parents.Length!=1 || parents[0].RefEntityType.FullName!=host.FullName)
            throw new InvalidOperationException($"Selection collection requires one explicit reference to its owner: {host.Name}.{property.PropertyName}.");
        binding.ChildType=child;
        binding.ParentField=parents[0].RefIdProperty.Name;
        binding.Storage="collection";
        binding.Multiple=true;
    }
}
