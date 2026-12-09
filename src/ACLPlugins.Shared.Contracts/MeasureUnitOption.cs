using ACL.SharedEntities;
namespace ACLPlugins.Shared.Contracts;

public sealed class MeasureUnitOption
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Symbol { get; set; }
    public MeasureUnitCategory Category { get; set; }
    public int Precision { get; set; }
}
