namespace ACLPlugins.Shared.Contracts;
public sealed class TaxonomyTermOption
{
    public long Id {get;init;}
    public long ParentId {get;init;}
    public string Code {get;init;}="";
    public string Name {get;init;}="";
    public bool IsLeaf {get;init;}
}
