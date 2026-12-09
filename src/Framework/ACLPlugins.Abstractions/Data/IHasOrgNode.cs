namespace ACLPlugins.Data;

/// <summary>业务数据的登录组织仍为 OrgId；NodeCode 表示其所属组织节点。</summary>
public interface IHasOrgNode : IHasOrg
{
    string NodeCode { get; set; }
}

/// <summary>当前会话内可访问的节点，空集合表示无数据权限。</summary>
public interface IOrganizationDataScope
{
    System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyCollection<string>> GetNodeCodesAsync(string permissionCode);
}
