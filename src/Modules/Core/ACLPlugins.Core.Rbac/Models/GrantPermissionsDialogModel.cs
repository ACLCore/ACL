using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Models;

public sealed class GrantPermissionsDialogModel
{
    public IPermissionImplications Implications { get; set; } = new PermissionImplications();
    private HashSet<string>? _expandedDirect;
    private PermissionExpansion? _expanded;
    public PermissionExpansion EffectivePermissions
    {
        get
        {
            if (_expanded == null || _expandedDirect == null || !_expandedDirect.SetEquals(SelectedCodes))
            {
                _expandedDirect = new HashSet<string>(SelectedCodes, StringComparer.Ordinal);
                _expanded = Implications.Expand(SelectedCodes);
            }
            return _expanded;
        }
    }

    public long RoleId { get; set; }
    public string RoleName { get; set; } = "当前角色";
    public List<PermissionCatalogNode> Tree { get; set; } = new();
    public HashSet<string> SelectedCodes { get; set; } = new(StringComparer.Ordinal);
}
