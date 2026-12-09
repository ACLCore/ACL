using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Commands;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Commands;

[Command(Label = "选择组织节点", Icon = "fluent:add-24-regular", PermissionCode = "CMD.Core.Rbac.SysUserGroupScope.Add")]
public sealed class AddGroupScopesHandler(ISqlSugarClient db, IServiceProvider sp, IRepository<SysUserGroupScope> rows, IUnitOfWorkManager uow)
    : LinkAppendHandler<AddGroupScopesRequest, string>
{
    protected override string Unit => "个节点";
    protected override string ParentPrompt => "请先保存用户组";
    protected override string TargetPrompt => "请选择组织节点";
    protected override string MissingReason => "节点不存在";
    protected override string ExistsReason => "已在范围中";
    protected override long ParentIdOf(AddGroupScopesRequest data) => data.GroupId;
    protected override IReadOnlyList<string> KeysOf(AddGroupScopesRequest data) => data.NodeCodes;
    protected override async Task<IReadOnlyDictionary<string, LinkAppendItem>> LoadTargetsAsync(IReadOnlyList<string> keys)
        => (await db.Queryable<SysOrg>().Where(x => keys.Contains(x.OrgCode) && !x.IsDeleted).ToListAsync())
            .ToDictionary(x => x.OrgCode, x => new LinkAppendItem(x.Id, x.OrgCode, x.OrgName));
    protected override async Task<IReadOnlyCollection<string>> LoadExistingAsync(long parent)
        => await db.Queryable<SysUserGroupScope>().Where(x => x.GroupId == parent && !x.IsDeleted).Select(x => x.NodeCode).ToListAsync();
    protected override async Task<IReadOnlyDictionary<string, ClientReason>> RejectAsync(long parent, IReadOnlyList<string> keys)
    {
        var link = await db.Queryable<SysUserGroup>().Where(x => x.Id == parent && !x.IsDeleted).FirstAsync()
            ?? throw new InvalidRequestException("请先保存用户组。");
        await GroupScopeRules.ValidateAsync(link.OrgId, sp);
        var eligible = OrganizationScopeNodes.Selectable(await db.Queryable<SysOrg>().Where(x => !x.IsDeleted).ToListAsync(), link.OrgId!);
        return keys.Where(x => !eligible.Contains(x)).ToDictionary(x => x, x => (ClientReason)"节点不在本组织范围内");
    }
    protected override async Task InsertAsync(long parent, IReadOnlyList<string> keys)
        => await uow.ExecuteTransactionAsync(async () => {
            foreach (var code in keys)
            {
                var row = new SysUserGroupScope { GroupId = parent, NodeCode = code };
                await GroupScopeRules.OnSavingAsync(row, DataAction.Insert, sp);
                await rows.InsertAsync(row);
            }
        }, typeof(SysUserGroupScope));
}
public sealed class AddGroupScopesRequest
{
    public long GroupId { get; set; }
    public List<string> NodeCodes { get; set; } = new();
}
