using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Commands;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Commands
{
    /// <summary>用户页「所属角色」：多选角色，立刻写入。</summary>
    [Command(Label = "添加角色", Icon = "fluent:shield-add-24-regular", Appearance = "stealth", PermissionCode = "CMD.Core.Users.SysUserRoleLink.Add")]
    public sealed class AddUserRolesHandler : LinkAppendHandler<AddUserRolesRequest, long>
    {
        private readonly IServiceProvider _sp;
        private readonly ISqlSugarClient _db;

        public AddUserRolesHandler(IServiceProvider sp, ISqlSugarClient db)
        {
            _sp = sp;
            _db = db;
        }

        protected override string Unit => "个角色";
        protected override string ParentPrompt => "请先选择用户";
        protected override string TargetPrompt => "请先选择角色";
        protected override string ExistsReason => "已拥有该角色";
        protected override long ParentIdOf(AddUserRolesRequest data) => data.UserId;
        protected override IReadOnlyList<long> KeysOf(AddUserRolesRequest data) => data.RoleIds ?? new List<long>();

        protected override async Task<IReadOnlyDictionary<long, LinkAppendItem>> LoadTargetsAsync(IReadOnlyList<long> keys)
        {
            var roles = await _db.Queryable<SysRole>().Where(r => keys.Contains(r.Id) && !r.IsDeleted).ToListAsync();
            return roles.ToDictionary(r => r.Id, r => new LinkAppendItem(r.Id, r.RoleCode, r.RoleName ?? ""));
        }

        protected override async Task<IReadOnlyCollection<long>> LoadExistingAsync(long userId)
        {
            return await _db.Queryable<SysUserOrgRole>()
                .Where(x => x.UserId == userId && !x.IsDeleted)
                .Select(x => x.RoleId)
                .ToListAsync();
        }

        protected override Task<IReadOnlyDictionary<long, ClientReason>> RejectAsync(long userId, IReadOnlyList<long> candidates)
            => Task.FromResult<IReadOnlyDictionary<long, ClientReason>>(new Dictionary<long, ClientReason>());

        protected override async Task InsertAsync(long userId, IReadOnlyList<long> keys)
        {
            var uow = _sp.GetRequiredService<IUnitOfWorkManager>();
            await uow.ExecuteTransactionAsync(async () =>
            {
                foreach (var roleId in keys)
                    await RoleOrgGrant.GrantAsync(_sp, userId, roleId);
            }, typeof(SysUserOrg), typeof(SysUserOrgRole));
        }
    }

    public sealed class AddUserRolesRequest
    {
        public long UserId { get; set; }
        public List<long>? RoleIds { get; set; }
    }
}
