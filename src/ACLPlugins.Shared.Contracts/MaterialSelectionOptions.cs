using ACL.SharedEntities;
namespace ACLPlugins.Shared.Contracts;

public sealed class MItemCategoryOption
{
    public long Id { get; set; }
    public long ParentId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public MItemType? ItemType { get; set; }
    public bool IsLeaf { get; set; }
}
public sealed class MItemPropertyDefinitionOption
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public MItemPropertyType PropertyType { get; set; }
}
