using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Commands;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Users.Commands;

[Command(
    Label = "设为默认组织",
    Icon = "fluent:star-24-regular",
    Appearance = "stealth",
    PermissionCode = "CMD.Core.Users.SysUserOrg.SetDefault")]
public sealed class SetDefaultUserOrgHandler : ViewCommandHandler<SetDefaultUserOrgRequest, object>
{
    private readonly ISqlSugarClient _db;
    private readonly IServiceProvider _services;

    public SetDefaultUserOrgHandler(ISqlSugarClient db, IServiceProvider services)
    {
        _db = db;
        _services = services;
    }

    protected override async Task<object?> ExecuteCoreAsync(SetDefaultUserOrgRequest? data, ViewCommandArgs args)
    {
        var id = data?.UserOrgId ?? 0;
        if (id <= 0) return CommandResult.Fail("请先选择一个组织。");

        var target = await _db.Queryable<SysUserOrg>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (target == null) return CommandResult.Fail("该组织成员关系不存在或已删除，请刷新后重试。");

        var current = _services.GetService<ICurrentUserService>();
        var guard = OrgMembershipGuards.Require(_services.GetService<IOrgMembershipGuard>(), current);
        if (guard != null)
        {
            await guard.EnsureCanEditMembershipsOfAsync(target.UserId);
            await guard.EnsureCanManageMembershipAsync(target.OrgId, false);
        }

        async Task SetDefaultAsync()
        {
            var userLocked = await _db.Updateable<SysUser>()
                .SetColumns(x => new SysUser { SecurityStamp = x.SecurityStamp })
                .Where(x => x.Id == target.UserId && !x.IsDeleted)
                .ExecuteCommandAsync();
            if (userLocked != 1)
                throw new InvalidRequestException("用户已不存在，请刷新后重试。");

            var latest = await _db.Queryable<SysUserOrg>()
                .Where(x => x.Id == id && x.UserId == target.UserId && !x.IsDeleted)
                .FirstAsync();
            if (latest == null)
                throw new InvalidRequestException("该组织成员关系已变化，请刷新后重试。");

            await _db.Updateable<SysUserOrg>()
                .SetColumns(x => x.IsDefault == false)
                .Where(x => x.UserId == latest.UserId && !x.IsDeleted)
                .ExecuteCommandAsync();
            var updated = await _db.Updateable<SysUserOrg>()
                .SetColumns(x => x.IsDefault == true)
                .Where(x => x.Id == latest.Id && x.UserId == latest.UserId && !x.IsDeleted)
                .ExecuteCommandAsync();
            if (updated != 1)
                throw new InvalidRequestException("设置默认组织失败，请刷新后重试。");

            var defaultCount = await _db.Queryable<SysUserOrg>()
                .CountAsync(x => x.UserId == latest.UserId && x.IsDefault && !x.IsDeleted);
            if (defaultCount != 1)
                throw new InvalidRequestException("默认组织状态异常，请重试。");

            await UserOrgAuthorizationRules.AuditAsync(latest, $"设置默认组织: {latest.OrgId}", _services);
        }

        if (_db.Ado.Transaction != null)
            await SetDefaultAsync();
        else
        {
            var transaction = await _db.Ado.UseTranAsync(SetDefaultAsync);
            if (!transaction.IsSuccess)
                throw transaction.ErrorException ?? new InvalidRequestException("设置默认组织失败，请重试。");
        }

        return CommandResult.Refresh("默认组织已更新。");
    }
}

public sealed class SetDefaultUserOrgRequest
{
    public long UserOrgId { get; set; }
}
