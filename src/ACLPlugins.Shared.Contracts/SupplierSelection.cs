namespace ACLPlugins.Shared.Contracts;

public sealed class SupplierOption
{
    public long Id {get;set;}
    public string Code {get;set;}="";
    public string Name {get;set;}="";
    public string Status {get;set;}="";
}

public sealed class SupplierMaterialOption
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}
