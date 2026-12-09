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
    /// <summary>角色页「用户」：多选用户，立刻写入。还没有任何组织的用户会补上该角色的适用组织。</summary>
    [Command(Label = "添加用户", Icon = "fluent:person-add-24-regular", Appearance = "stealth", PermissionCode = "CMD.Core.Rbac.SysRoleMember.Add")]
    public sealed class AddRoleUsersHandler : LinkAppendHandler<AddRoleUsersRequest, long>
    {
        private readonly IServiceProvider _sp;
        private readonly ISqlSugarClient _db;

        public AddRoleUsersHandler(IServiceProvider sp, ISqlSugarClient db)
        {
            _sp = sp;
            _db = db;
        }

        protected override string Unit => "人";
        protected override string ParentPrompt => "请先选择角色";
        protected override string TargetPrompt => "请先选择用户";
        protected override string ExistsReason => "已拥有该角色";
        protected override long ParentIdOf(AddRoleUsersRequest data) => data.RoleId;
        protected override IReadOnlyList<long> KeysOf(AddRoleUsersRequest data) => data.UserIds ?? new List<long>();

        protected override async Task<IReadOnlyDictionary<long, LinkAppendItem>> LoadTargetsAsync(IReadOnlyList<long> keys)
        {
            var users = await _db.Queryable<SysUser>().Where(u => keys.Contains(u.Id) && !u.IsDeleted).ToListAsync();
            return users.ToDictionary(u => u.Id, u => new LinkAppendItem(u.Id, u.UserCode, u.UserName));
        }

        protected override async Task<IReadOnlyCollection<long>> LoadExistingAsync(long roleId)
        {
            return await _db.Queryable<SysUserOrgRole>()
                .Where(a => a.RoleId == roleId && !a.IsDeleted)
                .Select(a => a.UserId)
                .ToListAsync();
        }

        protected override Task<IReadOnlyDictionary<long, ClientReason>> RejectAsync(long roleId, IReadOnlyList<long> candidates)
            => Task.FromResult<IReadOnlyDictionary<long, ClientReason>>(new Dictionary<long, ClientReason>());

        protected override async Task InsertAsync(long roleId, IReadOnlyList<long> keys)
        {
            var uow = _sp.GetRequiredService<IUnitOfWorkManager>();
            await uow.ExecuteTransactionAsync(async () =>
            {
                foreach (var userId in keys)
                    await RoleOrgGrant.GrantAsync(_sp, userId, roleId);
            }, typeof(SysUserOrg), typeof(SysUserOrgRole));
        }
    }

    public sealed class AddRoleUsersRequest
    {
        public long RoleId { get; set; }
        public List<long>? UserIds { get; set; }
    }
}
