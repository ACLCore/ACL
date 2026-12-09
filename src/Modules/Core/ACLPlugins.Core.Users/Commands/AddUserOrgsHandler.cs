using ACLPlugins.Abstractions.Routing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Commands;
using ACLPlugins.Core.Users.Services;
using ACLPlugins.Data;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Users.Commands
{
    /// <summary>
    /// 用户详情「所属组织」子表多选追加组织。SYS_USER_ORG 存的是组织编码，不是 Id。
    /// 校验和逐行维护同一套：只能动自己范围内的人和组织，组织管理员标记这条命令一律不给。
    /// </summary>
    [Command(
        Label = "新增",
        Icon = "fluent:add-24-regular",
        Appearance = "stealth",
        PermissionCode = "CMD.Core.Users.SysUserOrg.Add")]
    public sealed class AddUserOrgsHandler : LinkAppendHandler<AddUserOrgsRequest, string>
    {
        private readonly IClientErrorMapper? _errorMapper;
        private readonly ISqlSugarClient _db;
        private readonly IRepository<SysUserOrg> _links;
        private readonly IUnitOfWorkManager _uow;
        private readonly ICurrentUserService? _currentUser;
        private readonly IOrgMembershipGuard? _guard;

        public AddUserOrgsHandler(
            ISqlSugarClient db,
            IRepository<SysUserOrg> links,
            IUnitOfWorkManager uow,
            ICurrentUserService? currentUser = null,
            IOrgMembershipGuard? guard = null,
            IClientErrorMapper? errorMapper = null)
        {
            _errorMapper = errorMapper;
            _db = db;
            _links = links;
            _uow = uow;
            _currentUser = currentUser;
            _guard = guard;
        }

        protected override string Unit => "个组织";
        protected override string ParentPrompt => "请先选择用户";
        protected override string TargetPrompt => "请先选择组织";
        protected override string MissingReason => "组织不存在";
        protected override string ExistsReason => "已在该组织";

        /// <summary>组织编码比大小写没有意义，去重和比对一律忽略大小写。</summary>
        protected override IEqualityComparer<string>? KeyComparer => StringComparer.OrdinalIgnoreCase;

        protected override long ParentIdOf(AddUserOrgsRequest data) => data.UserId;

        protected override IReadOnlyList<string> KeysOf(AddUserOrgsRequest data)
            => (data.OrgCodes ?? new List<string>()).Select(c => (c ?? string.Empty).Trim()).ToList();

        protected override async Task<IReadOnlyDictionary<string, LinkAppendItem>> LoadTargetsAsync(IReadOnlyList<string> keys)
        {
            var orgs = await _db.Queryable<SysOrg>()
                .Where(o => keys.Contains(o.OrgCode) && o.IsDeleted == false)
                .ToListAsync();
            var map = new Dictionary<string, LinkAppendItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var org in orgs) map[org.OrgCode] = new LinkAppendItem(org.Id, org.OrgCode, org.OrgName);
            return map;
        }

        protected override async Task<IReadOnlyCollection<string>> LoadExistingAsync(long userId)
            => await _db.Queryable<SysUserOrg>()
                .Where(x => x.UserId == userId && x.IsDeleted == false)
                .Select(x => x.OrgId)
                .ToListAsync();

        protected override async Task<IReadOnlyDictionary<string, ACLPlugins.Abstractions.Routing.ClientReason>> RejectAsync(long userId, IReadOnlyList<string> candidates)
        {
            var refused = new Dictionary<string, ACLPlugins.Abstractions.Routing.ClientReason>(StringComparer.OrdinalIgnoreCase);

            // 守卫缺失时只放行全局管理员，和逐行维护同一套约定
            var guard = OrgMembershipGuards.Require(_guard, _currentUser);

            if (guard != null)
            {
                try
                {
                    await guard.EnsureCanEditMembershipsOfAsync(userId);
                }
                catch (System.Exception ex) when (ex is ACLPlugins.Abstractions.Routing.AppException or System.InvalidOperationException)
                {
                    foreach (var code in candidates) refused[code] = MapReason(_errorMapper, ex, "AddUserOrgs");
                    return refused;
                }
            }

            var nodes = await _db.Queryable<SysOrg>().Where(o => !o.IsDeleted).ToListAsync();
            foreach (var code in candidates)
                if (OrganizationScopeNodes.Eligible(nodes, code).Count == 0)
                    refused[code] = "请选择启用且允许登录的组织";

            if (guard != null)
            {
                foreach (var code in candidates)
                {
                    if (refused.ContainsKey(code)) continue;
                    // 这条命令从不设置组织管理员标记，所以 touchesOrgAdmin 传 false
                    try { await guard.EnsureCanManageMembershipAsync(code, false); }
                    catch (System.Exception ex) when (ex is ACLPlugins.Abstractions.Routing.AppException or System.InvalidOperationException) { refused[code] = MapReason(_errorMapper, ex, "AddUserOrgs"); }
                }
            }

            return refused;
        }

        /// <summary>用户一个默认组织都没有时，这批里的第一个补上默认标记。</summary>
        protected override async Task InsertAsync(long userId, IReadOnlyList<string> orgCodes)
        {
            var hasDefault = await _db.Queryable<SysUserOrg>()
                .AnyAsync(x => x.UserId == userId && x.IsDefault && x.IsDeleted == false);

            var rows = orgCodes.Select((code, index) => new SysUserOrg
            {
                UserId = userId,
                OrgId = code,
                IsDefault = !hasDefault && index == 0,
                IsOrgAdmin = false
            });

            await _uow.ExecuteTransactionAsync(async () =>
            {
                await _links.InsertManyAsync(rows);
            }, typeof(SysUserOrg));
        }

        /// <summary>写 RBAC 审计并清该用户的权限缓存。新增组织不踢下线，和逐行维护一致。</summary>
        protected override async Task OnAppendedAsync(long userId, IReadOnlyList<string> orgCodes)
        {
            var guard = OrgMembershipGuards.Require(_guard, _currentUser);
            if (guard == null) return;
            foreach (var code in orgCodes)
            {
                await guard.RecordMembershipChangeAsync(userId, null, false, code, false, kick: false);
            }
        }
    }

    public sealed class AddUserOrgsRequest
    {
        public long UserId { get; set; }
        public List<string>? OrgCodes { get; set; }
    }
}
