using System.Text.Json;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Users.Pages.Profile;
using ACLPlugins.Core.Users.Services;
using ACLPlugins.Data;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.Services;
using Microsoft.Extensions.Logging;
using Microsoft.FluentUI.AspNetCore.Components;
using SqlSugar;

namespace ACLPlugins.Core.Users.Pages;

public partial class UserProfilePage
{
    private readonly UserProfileLoad _load = new();
    private bool _ready;
    private bool _loadFailed;
    private SysUser? _user;
    private string _activeTab = "profile";
    private string _orgDisplayName = UserProfileText.NoOrganization;
    private List<string> _roleNames = new();
    private List<UserOrgViewItem> _userOrgs = new();
    private List<UserRoleViewItem> _userRoles = new();
    private List<UserGroupViewItem> _userGroups = new();
    private List<SysLoginLog> _loginLogs = new();
    private ProfileEditModel _profileModel = new();
    private UserSignatureConfig _sigData = new();
    private bool _savingProfile;

    protected override async Task OnInitializedAsync()
    {
        await Finish(_load.RunOnce(LoadAuthenticatedUserAsync, RecordLoadFailure));
    }

    private void RecordLoadFailure(Exception ex)
        => Logger.LogError(ex, "[UserProfile] 个人中心加载失败");

    private async Task Finish(Task<bool> load)
    {
        var ok = await load;
        if (!ok && _user == null)
            _loadFailed = true;
        _ready = true;
    }

    private async Task LoadAuthenticatedUserAsync()
    {
        _user = await UserProfileIdentityService.ResolveAuthenticatedUserAsync(Db, CurrentUser);
        if (_user != null)
            await PopulateUserExtraAsync();
    }

    private async Task PopulateUserExtraAsync()
    {
        if (_user == null) return;

        _profileModel = new ProfileEditModel
        {
            UserName = _user.UserName,
            Phone = _user.Phone,
            Email = _user.Email,
            Description = _user.Description
        };

        var orgCode = CurrentUser.OrgId;
        var allOrgs = await Db.Queryable<SysOrg>().Where(o => !o.IsDeleted).ToListAsync();
        var orgNameByCode = allOrgs
            .Where(o => !string.IsNullOrWhiteSpace(o.OrgCode))
            .GroupBy(o => o.OrgCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().OrgName ?? g.Key, StringComparer.OrdinalIgnoreCase);

        // 1. 多组织与数据范围
        var memberships = await Db.Queryable<SysUserOrg>()
            .Where(m => m.UserId == _user.Id && !m.IsDeleted)
            .OrderByDescending(m => m.IsDefault)
            .ToListAsync();
        var membershipIds = memberships.Select(m => m.Id).ToList();
        var orgScopes = membershipIds.Count == 0
            ? new List<SysUserOrgScope>()
            : await Db.Queryable<SysUserOrgScope>()
                .Where(s => membershipIds.Contains(s.UserOrgId) && !s.IsDeleted)
                .ToListAsync();
        var scopesByMembership = orgScopes.GroupBy(s => s.UserOrgId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.NodeCode).Distinct(StringComparer.Ordinal).ToList());

        _userOrgs = memberships.Select(m =>
        {
            var nodes = scopesByMembership.GetValueOrDefault(m.Id) ?? new List<string>();
            var extraNodes = nodes.Where(n => !string.Equals(n, m.OrgId, StringComparison.OrdinalIgnoreCase)).ToList();
            return new UserOrgViewItem
            {
                OrgCode = m.OrgId,
                OrgName = UserProfileText.OrgName(m.OrgId, orgNameByCode),
                IsDefault = m.IsDefault,
                IsOrgAdmin = m.IsOrgAdmin,
                ScopeSummary = extraNodes.Count == 0
                    ? "本组织"
                    : string.Join("、", extraNodes.Select(n => orgNameByCode.GetValueOrDefault(n, n)))
            };
        }).ToList();

        _orgDisplayName = UserProfileText.CurrentOrganization(orgCode, _userOrgs, orgNameByCode);

        // 2. 所属用户组
        var groupMembers = await Db.Queryable<SysUserGroupMember, SysUserGroup>((m, g) => m.GroupId == g.Id)
            .Where((m, g) => m.UserId == _user.Id && !m.IsDeleted && !g.IsDeleted)
            .Select((m, g) => new { m.MemberType, g.Id, g.GroupCode, g.GroupName, g.OrgId, g.IsEnabled })
            .ToListAsync();

        _userGroups = groupMembers.Select(x => new UserGroupViewItem
        {
            GroupId = x.Id,
            GroupCode = x.GroupCode,
            GroupName = x.GroupName,
            OrgName = UserProfileText.OrgName(x.OrgId, orgNameByCode),
            IsOwner = x.MemberType == UserGroupMemberType.Owner
        }).ToList();

        // 3. 现有角色（直派 + 用户组继承）
        var directRoleIds = await Db.Queryable<SysUserOrgRole>()
            .Where(ur => ur.UserId == _user.Id && !ur.IsDeleted)
            .Select(ur => ur.RoleId)
            .ToListAsync();

        var activeGroupIds = groupMembers.Where(g => g.IsEnabled).Select(g => g.Id).ToList();
        var groupRoleLinks = activeGroupIds.Count == 0
            ? new List<SysUserGroupRole>()
            : await Db.Queryable<SysUserGroupRole>()
                .Where(gr => activeGroupIds.Contains(gr.GroupId) && !gr.IsDeleted)
                .ToListAsync();

        var allRoleIds = directRoleIds.Concat(groupRoleLinks.Select(gr => gr.RoleId)).Distinct().ToList();
        var roles = allRoleIds.Count == 0
            ? new List<SysRole>()
            : await Db.Queryable<SysRole>()
                .Where(r => allRoleIds.Contains(r.Id) && !r.IsDeleted && r.IsEnabled)
                .ToListAsync();
        var roleOrgs = allRoleIds.Count == 0
            ? new List<SysRoleOrg>()
            : await Db.Queryable<SysRoleOrg>()
                .Where(ro => allRoleIds.Contains(ro.RoleId) && !ro.IsDeleted)
                .ToListAsync();
        var roleOrgsByRole = roleOrgs.GroupBy(ro => ro.RoleId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.OrgId).Distinct(StringComparer.Ordinal).ToList());
        var groupNameById = groupMembers.GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.First().GroupName);
        var directSet = directRoleIds.ToHashSet();

        _userRoles = roles.OrderBy(r => r.RoleCode, StringComparer.OrdinalIgnoreCase).Select(r =>
        {
            var sources = new List<string>();
            if (directSet.Contains(r.Id)) sources.Add("直接分配");
            foreach (var gr in groupRoleLinks.Where(x => x.RoleId == r.Id))
            {
                if (groupNameById.TryGetValue(gr.GroupId, out var gName))
                    sources.Add($"用户组: {gName}");
            }
            var rOrgs = roleOrgsByRole.GetValueOrDefault(r.Id) ?? new List<string>();
            var orgSummary = rOrgs.Count == 0
                ? "-"
                : string.Join("、", rOrgs.Select(c => UserProfileText.OrgName(c, orgNameByCode)).Distinct());

            return new UserRoleViewItem
            {
                RoleCode = r.RoleCode,
                RoleName = r.RoleName,
                OrgSummary = orgSummary,
                SourceText = string.Join(" / ", sources.Distinct())
            };
        }).ToList();

        _roleNames = _userRoles.Select(r => r.RoleName).Distinct().ToList();

        await LoadSignatureConfigAsync(_user.Id);
        await LoadLoginLogsAsync();
    }

    private async Task LoadSignatureConfigAsync(long userId)
    {
        try
        {
            var config = await Db.Queryable<SysUserTableConfig>()
                .Where(c => c.UserId == userId.ToString() && c.TableId == "SYS_USER_SIGNATURE")
                .FirstAsync();
            if (config != null && !string.IsNullOrWhiteSpace(config.ConfigJson))
                _sigData = JsonSerializer.Deserialize<UserSignatureConfig>(config.ConfigJson) ?? new UserSignatureConfig();
        }
        catch
        {
            _sigData = new UserSignatureConfig();
        }
    }

    private async Task LoadLoginLogsAsync()
    {
        if (_user == null) return;
        _loginLogs = await Db.Queryable<SysLoginLog>()
            .Where(l => l.UserId == _user.Id || l.UserCode == _user.UserCode)
            .OrderByDescending(l => l.LoginTime)
            .Take(10)
            .ToListAsync();
    }

    private void ResetProfile()
    {
        if (_user == null) return;
        _profileModel = new ProfileEditModel
        {
            UserName = _user.UserName,
            Phone = _user.Phone,
            Email = _user.Email,
            Description = _user.Description
        };
        AppNotificationService.ShowInfo("已重置为当前信息");
    }

    private async Task SaveProfileAsync()
    {
        if (_user == null || _savingProfile) return;
        if (string.IsNullOrWhiteSpace(_profileModel.UserName))
        {
            AppNotificationService.ShowWarning("用户姓名不能为空");
            return;
        }

        _savingProfile = true;
        try
        {
            var updated = await UserProfileIdentityService.UpdateOwnProfileAsync(Db, CurrentUser, _profileModel);
            if (!updated)
            {
                AppNotificationService.ShowWarning("当前登录身份无效，无法更新个人资料");
                return;
            }

            _user.UserName = _profileModel.UserName.Trim();
            _user.Phone = _profileModel.Phone?.Trim();
            _user.Email = _profileModel.Email?.Trim();
            _user.Description = _profileModel.Description?.Trim();

            AppNotificationService.ShowSuccess("个人基本信息已更新");
        }
        catch (Exception ex)
        {
            await AppNotificationService.ShowMessageBoxAsync(ex.Message, "保存失败", "error");
        }
        finally
        {
            _savingProfile = false;
        }
    }
}
