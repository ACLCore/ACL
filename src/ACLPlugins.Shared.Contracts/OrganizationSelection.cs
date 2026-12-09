namespace ACLPlugins.Shared.Contracts;

public sealed class OrganizationOption
{
    public long Id {get;init;}
    public long ParentId {get;init;}
    public string OrgCode {get;init;}="";
    public string OrgName {get;init;}="";
}
