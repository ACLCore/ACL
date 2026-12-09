namespace ACLPlugins.Shared.Contracts;

public sealed class SysUserOption
{
    public long Id { get; set; }
    public string UserCode { get; set; } = "";
    public string UserName { get; set; } = "";
    public bool IsEnabled { get; set; }
    public string AccountStatus { get; set; } = "";
}
public sealed class SysRoleOption
{
    public long Id { get; set; }
    public string RoleCode { get; set; } = "";
    public string RoleName { get; set; } = "";
}
public sealed class SysUserGroupOption
{
    public long Id { get; set; }
    public string GroupCode { get; set; } = "";
    public string GroupName { get; set; } = "";
}
