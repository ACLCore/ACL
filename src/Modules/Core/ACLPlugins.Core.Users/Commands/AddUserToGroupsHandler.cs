using ACLPlugins.Abstractions.Routing;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Commands;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Users.Commands
{
    /// <summary>
    /// 用户详情「所属组」子表：把当前用户加进多个用户组。
    /// 进组就拿到组上的角色，所以校验、审计、缓存失效一律交给 RBAC 的 <see cref="IUserGroupMembership"/>，
    /// 这里不直接往中间表插行。
    /// </summary>
    [Command(
        Label = "加入用户组",
        Icon = "fluent:add-24-regular",
        Appearance = "stealth",
        PermissionCode = "CMD.Core.Users.SysUserGroupMember.Add")]
    public sealed class AddUserToGroupsHandler : LinkAppendHandler<AddUserToGroupsRequest, long>
    {
        private readonly IClientErrorMapper? _errorMapper;
        private readonly ISqlSugarClient _db;
        private readonly IUserGroupMembership? _membership;

        public AddUserToGroupsHandler(ISqlSugarClient db, IUserGroupMembership? membership = null, IClientErrorMapper? errorMapper = null)
        {
            _errorMapper = errorMapper;
            _db = db;
            _membership = membership;
        }

        protected override string Unit => "个用户组";
        protected override string ParentPrompt => "请先选择用户";
        protected override string TargetPrompt => "请先选择用户组";
        protected override string MissingReason => "用户组不存在";
        protected override string ExistsReason => "已在该组内";

        protected override Task OnExecutingAsync(AddUserToGroupsRequest? data, ViewCommandArgs args)
        {
            if (_membership == null)
                throw new InvalidOperationException("用户组服务不可用，无法维护用户所属组。");
            return Task.CompletedTask;
        }

        protected override long ParentIdOf(AddUserToGroupsRequest data) => data.UserId;

        protected override IReadOnlyList<long> KeysOf(AddUserToGroupsRequest data)
            => data.GroupIds ?? new List<long>();

        protected override async Task<IReadOnlyDictionary<long, LinkAppendItem>> LoadTargetsAsync(IReadOnlyList<long> keys)
            => (await _db.Queryable<SysUserGroup>()
                    .Where(g => keys.Contains(g.Id) && g.IsDeleted == false)
                    .ToListAsync())
                .ToDictionary(g => g.Id, g => new LinkAppendItem(g.Id, g.GroupCode, g.GroupName));

        protected override async Task<IReadOnlyCollection<long>> LoadExistingAsync(long userId)
            => await _db.Queryable<SysUserGroupMember>()
                .Where(m => m.UserId == userId && m.IsDeleted == false)
                .Select(m => m.GroupId)
                .ToListAsync();

        /// <summary>组织范围、组上角色能不能分配，全由 RBAC 判断，这里只把原因转成逐条提示。</summary>
        protected override async Task<IReadOnlyDictionary<long, ACLPlugins.Abstractions.Routing.ClientReason>> RejectAsync(long userId, IReadOnlyList<long> candidates)
        {
            var refused = new Dictionary<long, ACLPlugins.Abstractions.Routing.ClientReason>();

            var disabled = await _db.Queryable<SysUserGroup>()
                .Where(g => candidates.Contains(g.Id) && !g.IsEnabled)
                .Select(g => g.Id)
                .ToListAsync();
            foreach (var id in disabled) refused[id] = "用户组已停用";

            foreach (var groupId in candidates)
            {
                if (refused.ContainsKey(groupId)) continue;
                try { await _membership!.EnsureCanJoinAsync(groupId, userId); }
                catch (System.Exception ex) when (ex is ACLPlugins.Abstractions.Routing.AppException or System.InvalidOperationException) { refused[groupId] = MapReason(_errorMapper, ex, "AddUserToGroups"); }
            }

            return refused;
        }

        /// <summary>一个组一次事务：审计和权限缓存由 RBAC 在同一事务里写，不在这里补。</summary>
        protected override async Task InsertAsync(long userId, IReadOnlyList<long> groupIds)
        {
            foreach (var groupId in groupIds)
            {
                await _membership!.JoinAsync(groupId, userId);
            }
        }
    }

    public sealed class AddUserToGroupsRequest
    {
        public long UserId { get; set; }
        public List<long>? GroupIds { get; set; }
    }
}
