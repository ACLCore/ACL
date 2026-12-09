using ACL.SharedEntities;
namespace ACLPlugins.Shared.Contracts;

public sealed class MItemOption
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Model { get; set; }
    public string? Specification { get; set; }
    public string? Color { get; set; }
    public MItemType Type { get; set; }
    public string UnitCode { get; set; } = "";
}
