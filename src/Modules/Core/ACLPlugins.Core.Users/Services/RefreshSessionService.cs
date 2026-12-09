using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Users.Services.Identity;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>刷新会话：令牌所属用户和它记住的会话组织。</summary>
    public sealed record RefreshSession(SysUser User, string? OrgId, string? NodeCode, string? NodeType);

    /// <summary>
    /// 刷新会话的唯一读写入口（SYS_USER_TOKEN 中 Refresh/RefreshToken 行）。
    /// 会话组织跟着会话存：登录写入、切组织更新、刷新时恢复并重新校验成员资格。
    /// 刷新是匿名入口，组织只能从这里来，不能从当前用户取。
    /// 调用方负责开系统会话（登录、刷新都是匿名入口）。
    /// </summary>
    public static class RefreshSessionService
    {
        public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

        /// <summary>每个用户最多保留的轮换记录条数（盗用检测窗口）；更早的旧令牌不再识别为盗用，只是无效。</summary>
        public const int MaxRotatedPerUser = 10;

        /// <summary>
        /// 库里只存令牌的 SHA-256（十六进制），不存明文：拖库拿不到可用的刷新令牌。
        /// 令牌本身是 128 位随机数，不需要加盐或慢哈希。
        /// </summary>
        internal static string Hash(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        /// <summary>按哈希查到行后再做一次常量时间比较，不依赖数据库比较的耗时特征。</summary>
        private static bool HashEquals(string? stored, string expectedHash) =>
            stored != null && CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(stored), Encoding.ASCII.GetBytes(expectedHash));

        /// <summary>登录：为用户签发新刷新令牌并记住会话组织。返回令牌明文（库里只存哈希）。</summary>
        public static async Task<string> IssueAsync(ISqlSugarClient db, SysUser user, string? orgId)
        {
            var value = NewTokenValue();
            // 登录顺手清掉该用户已过期的轮换记录：过期记录不再参与盗用检测，留着只会占地方
            var now = DateTime.UtcNow;
            await db.Deleteable<SysUserToken>()
                .Where(t => t.UserId == user.Id && t.LoginProvider == AclUserStore.RefreshTokenProvider
                    && t.Name == RotatedTokenName && t.ExpireTime < now)
                .ExecuteCommandAsync();
            var row = await FindByUserAsync(db, user.Id);
            if (row == null)
            {
                row = new SysUserToken
                {
                    Id = (EntityRuntime.IdGenerator ?? throw new InvalidOperationException("IdGenerator 未初始化")).NewId<long>(),
                    UserId = user.Id,
                    LoginProvider = AclUserStore.RefreshTokenProvider,
                    Name = AclUserStore.RefreshTokenName,
                };
                Apply(row, value, orgId);
                row.SecurityStamp = user.SecurityStamp;
                await db.Insertable(row).ExecuteCommandAsync();
            }
            else
            {
                Apply(row, value, orgId);
                row.SecurityStamp = user.SecurityStamp;
                await SaveAsync(db, row);
            }
            return value;
        }

        /// <summary>切组织：只更新这一行刷新会话的组织和节点，不改个人默认组织。</summary>
        public static async Task SwitchOrgAsync(ISqlSugarClient db, long userId, string orgId, string? nodeCode = null, string? nodeType = null)
        {
            async Task SaveSwitchAsync()
            {
                // 对本用户做不改值的行更新以持有事务写锁；并发切换和刷新排队。
                await db.Updateable<SysUser>()
                    .SetColumns(x => new SysUser { SecurityStamp = x.SecurityStamp })
                    .Where(x => x.Id == userId && !x.IsDeleted)
                    .ExecuteCommandAsync();
                var user = await db.Queryable<SysUser>().InSingleAsync(userId);
                if (user == null || !user.IsEnabled || !await SessionOrgPolicy.CanUseAsync(db, user, orgId))
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("无权切换到该组织。");

                var row = await FindByUserAsync(db, userId);
                if (row != null)
                {
                    row.OrgId = Normalize(orgId);
                    row.NodeCode = Normalize(nodeCode);
                    row.NodeType = Normalize(nodeType);
                    await SaveAsync(db, row);
                }
            }

            if (db.Ado.Transaction != null)
                await SaveSwitchAsync();
            else
            {
                var transaction = await db.Ado.UseTranAsync(SaveSwitchAsync);
                if (!transaction.IsSuccess)
                    throw new InvalidOperationException("切换组织失败，默认组织与会话已回滚。", transaction.ErrorException);
            }
        }

        /// <summary>已轮换出去的旧刷新令牌（同表，同一用户；会话过期后一并失效）。旧值再次出现即视为被盗用。</summary>
        public const string RotatedTokenName = "RotatedRefreshToken";

        /// <summary>
        /// 校验刷新令牌、用户状态及会话组织成员资格，通过后原子轮换令牌；失败返回 null。
        /// 令牌仅限一次性使用：若检测到已轮换旧令牌被重放（疑似盗用），立即作废整个刷新会话。
        /// </summary>
        public static async Task<(RefreshSession Session, string NewToken)?> RedeemAsync(ISqlSugarClient db, string refreshToken)
        {
            if (string.IsNullOrEmpty(refreshToken)) return null;
            var tokenHash = Hash(refreshToken);
            var row = await db.Queryable<SysUserToken>()
                .Where(t => t.LoginProvider == AclUserStore.RefreshTokenProvider
                    && t.Name == AclUserStore.RefreshTokenName
                    && t.Value == tokenHash)
                .FirstAsync();
            if (row == null || !HashEquals(row.Value, tokenHash))
            {
                await RevokeIfReusedAsync(db, tokenHash);
                return null;
            }
            if (row.ExpireTime.HasValue && row.ExpireTime.Value < DateTime.UtcNow) return null;

            var user = await db.Queryable<SysUser>().InSingleAsync(row.UserId);
            if (user == null || !user.IsEnabled) return null;
            if (user.ExpireTime.HasValue && DateTime.UtcNow > user.ExpireTime.Value) return null;
            // 改密、强制下线会轮换安全戳：签发后安全戳变了的会话作废
            if (!SessionStamp.Matches(user, row.SecurityStamp)) return null;

            var orgId = Normalize(row.OrgId);
            // 无组织只允许平台管理员的配置会话，普通用户必须仍有组织资格。
            if (orgId == null ? !user.IsAdmin : !await SessionOrgPolicy.CanUseAsync(db, user, orgId)) return null;

            var nodeCode = Normalize(row.NodeCode);
            var nodeType = Normalize(row.NodeType);
            if (nodeCode != null)
            {
                var node = await SessionContextPolicy.AllowAsync(db, user, orgId!, nodeCode);
                if (!node.Allowed)
                {
                    nodeCode = null;
                    nodeType = null;
                }
                else nodeType = node.NodeType;
            }

            var newToken = NewTokenValue();
            var newHash = Hash(newToken);
            var expire = DateTime.UtcNow.Add(Lifetime);
            var rowId = row.Id;
            // 条件更新：只有值仍是这枚旧令牌时才轮换，并发兑换只有一个改到 1 行
            var rotated = await db.Updateable<SysUserToken>()
                .SetColumns(t => new SysUserToken { Value = newHash, OrgId = orgId, NodeCode = nodeCode, NodeType = nodeType, ExpireTime = expire })
                .Where(t => t.Id == rowId && t.Value == tokenHash)
                .ExecuteCommandAsync();
            if (rotated != 1) return null;

            await RememberRotatedAsync(db, row.UserId, tokenHash, expire);
            return (new RefreshSession(user, orgId, nodeCode, nodeType), newToken);
        }

        /// <summary>登出 / 盗用：删掉用户的刷新会话和它的轮换记录。</summary>
        public static Task RevokeAsync(ISqlSugarClient db, long userId) =>
            db.Deleteable<SysUserToken>()
                .Where(t => t.UserId == userId && t.LoginProvider == AclUserStore.RefreshTokenProvider
                    && (t.Name == AclUserStore.RefreshTokenName || t.Name == RotatedTokenName))
                .ExecuteCommandAsync();

        private static async Task RevokeIfReusedAsync(ISqlSugarClient db, string tokenHash)
        {
            // 过期的轮换记录不算盗用证据：会话本来就过期了，旧值再出现只是无效，不能把用户新登录的会话撤掉
            var now = DateTime.UtcNow;
            var reused = await db.Queryable<SysUserToken>()
                .Where(t => t.LoginProvider == AclUserStore.RefreshTokenProvider
                    && t.Name == RotatedTokenName
                    && t.Value == tokenHash
                    && (t.ExpireTime == null || t.ExpireTime >= now))
                .FirstAsync();
            if (reused == null || !HashEquals(reused.Value, tokenHash)) return;

            // 盗用：撤销（删当前会话 + 轮换历史）和轮换安全戳在同一个事务里，要么都成要么都不成。
            // 任一步失败整体回滚、异常抛给调用方：轮换记录还在，下一次再拿旧值来仍会触发撤销（可重试）。
            var newStamp = Guid.NewGuid().ToString("N");
            async Task RevokeAndRestamp()
            {
                await RevokeAsync(db, reused.UserId);
                await db.Updateable<SysUser>()
                    .SetColumns(u => new SysUser { SecurityStamp = newStamp })
                    .Where(u => u.Id == reused.UserId)
                    .ExecuteCommandAsync();
            }
            if (db.Ado.Transaction != null)
            {
                await RevokeAndRestamp(); // 调用方已开事务：随它一起提交/回滚
            }
            else
            {
                var tran = await db.Ado.UseTranAsync(RevokeAndRestamp);
                if (!tran.IsSuccess)
                    throw new InvalidOperationException("撤销被盗用的刷新会话失败，已回滚", tran.ErrorException);
            }
            // 只在提交之后才通知授权快照失效（事务回滚时不能让别处以为安全戳已换）
            ACLPlugins.Abstractions.Security.AuthorizationChanges.Notify(); // 安全戳已轮换：本进程的请求级授权快照立即作废

            var user = await db.Queryable<SysUser>().InSingleAsync(reused.UserId);
            var audit = Serilog.Log.ForContext(Serilog.Core.Constants.SourceContextPropertyName, "Audit");
            audit.Warning("刷新令牌疑似被盗用：用户 {UserId}（{UserCode}）的已轮换令牌被再次使用，会话已撤销、安全戳已轮换",
                reused.UserId, user?.UserCode);
            // 会话已经断掉了；审计表写失败不能让刷新接口 500，但要大声记下来（上面的 Audit 日志已留底）
            try
            {
                    await db.Insertable(new SysLoginLog
                {
                    Id = EntityRuntime.NextLongId(),
                    UserId = reused.UserId,
                    UserCode = user?.UserCode ?? string.Empty,
                    UserName = user?.UserName,
                    LoginTime = DateTime.UtcNow,
                    Provider = "RefreshToken",
                    IsSuccess = false,
                    FailCode = TheftFailCode,
                    FailReason = "已轮换的刷新令牌被再次使用（疑似盗用）：刷新会话已撤销，安全戳已轮换，已签发的访问令牌全部失效",
                    CreatedBy = "system",
                }).ExecuteCommandAsync();
            }
            catch (Exception ex)
            {
                audit.Error(ex, "刷新令牌盗用事件写入 SYS_LOGIN_LOG 失败（用户 {UserId}）", reused.UserId);
            }
        }

        /// <summary>登录日志里盗用事件的失败码。</summary>
        public const string TheftFailCode = "REFRESH_TOKEN_REUSED";

        private static async Task RememberRotatedAsync(ISqlSugarClient db, long userId, string oldTokenHash, DateTime expire)
        {
            var now = DateTime.UtcNow;
            await db.Deleteable<SysUserToken>()
                .Where(t => t.UserId == userId && t.LoginProvider == AclUserStore.RefreshTokenProvider
                    && t.Name == RotatedTokenName && t.ExpireTime < now)
                .ExecuteCommandAsync();
            await db.Insertable(new SysUserToken
            {
                Id = (EntityRuntime.IdGenerator ?? throw new InvalidOperationException("IdGenerator 未初始化")).NewId<long>(),
                UserId = userId,
                LoginProvider = AclUserStore.RefreshTokenProvider,
                Name = RotatedTokenName,
                Value = oldTokenHash,
                ExpireTime = expire,
            }).ExecuteCommandAsync();

            // 每个用户只留最近 MaxRotatedPerUser 条（Id 单调递增，按 Id 取最新）
            var keep = await db.Queryable<SysUserToken>()
                .Where(t => t.UserId == userId && t.LoginProvider == AclUserStore.RefreshTokenProvider && t.Name == RotatedTokenName)
                .OrderBy(t => t.Id, OrderByType.Desc)
                .Take(MaxRotatedPerUser)
                .Select(t => t.Id)
                .ToListAsync();
            if (keep.Count < MaxRotatedPerUser) return;
            var oldestKept = keep.Min();
            await db.Deleteable<SysUserToken>()
                .Where(t => t.UserId == userId && t.LoginProvider == AclUserStore.RefreshTokenProvider
                    && t.Name == RotatedTokenName && t.Id < oldestKept)
                .ExecuteCommandAsync();
        }

        private static string NewTokenValue() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

        private static Task<SysUserToken> FindByUserAsync(ISqlSugarClient db, long userId) =>
            db.Queryable<SysUserToken>()
                .Where(t => t.UserId == userId
                    && t.LoginProvider == AclUserStore.RefreshTokenProvider
                    && t.Name == AclUserStore.RefreshTokenName)
                .FirstAsync();

        private static void Apply(SysUserToken row, string value, string? orgId)
        {
            row.Value = Hash(value);
            row.OrgId = Normalize(orgId);
            row.NodeCode = null;
            row.NodeType = null;
            row.ExpireTime = DateTime.UtcNow.Add(Lifetime);
        }

        // 按列更新：Updateable(row) 会读未预载的 User 导航，Seal 后登录签发刷新会话会炸
        private static Task<int> SaveAsync(ISqlSugarClient db, SysUserToken row)
        {
            var id = row.Id;
            var value = row.Value;
            var orgId = row.OrgId;
            var nodeCode = row.NodeCode;
            var nodeType = row.NodeType;
            var stamp = row.SecurityStamp;
            var expire = row.ExpireTime;
            return db.Updateable<SysUserToken>()
                .SetColumns(t => new SysUserToken
                {
                    Value = value,
                    OrgId = orgId,
                    NodeCode = nodeCode,
                    NodeType = nodeType,
                    SecurityStamp = stamp,
                    ExpireTime = expire
                })
                .Where(t => t.Id == id)
                .ExecuteCommandAsync();
        }

        private static string? Normalize(string? orgId) => string.IsNullOrWhiteSpace(orgId) ? null : orgId.Trim();
    }

    /// <summary>会话凭证上的安全戳与用户当前安全戳比对：刷新会话、切组织、JwtBearer 共用同一规则。</summary>
    public static class SessionStamp
    {
        /// <summary>见 <see cref="ACLPlugins.Abstractions.Security.SecurityStampRule"/>：两边都非空且一致。</summary>
        public static bool Matches(SysUser user, string? credentialStamp) =>
            ACLPlugins.Abstractions.Security.SecurityStampRule.Matches(user.SecurityStamp, credentialStamp);
    }

    /// <summary>会话组织能否被该用户使用：切组织和刷新共用同一判断。</summary>
    public static class SessionOrgPolicy
    {
        public static async Task<bool> CanUseAsync(ISqlSugarClient db, SysUser user, string orgId)
        {
            // 与 jinlong 一致：管理员也只切换已有的有效组织成员关系，切换不新增成员资格。
            return await UserOrgLookup.BelongsToAsync(db, user.Id, orgId);
        }
    }

    /// <summary>当前节点能否进入会话。空节点表示不收窄。平台管理员不要求数据范围行。</summary>
    public readonly record struct SessionNode(bool Allowed, string? NodeType);

    public static class SessionContextPolicy
    {
        public static async Task<SessionNode> AllowAsync(ISqlSugarClient db, SysUser user, string orgId, string? nodeCode)
        {
            if (string.IsNullOrWhiteSpace(nodeCode))
                return new SessionNode(true, null);
            nodeCode = nodeCode.Trim();
            var orgs = await db.Queryable<SysOrg>().Where(x => !x.IsDeleted).ToListAsync();
            var allowed = await ListCodesAsync(db, user, orgId, orgs);
            if (!allowed.Contains(nodeCode))
                return new SessionNode(false, null);
            var node = orgs.First(o => string.Equals(o.OrgCode, nodeCode, StringComparison.OrdinalIgnoreCase));
            var type = string.IsNullOrWhiteSpace(node.OrgType) ? null : node.OrgType.Trim();
            return new SessionNode(true, type);
        }

        /// <summary>这个人在该登录组织下可以进入的节点。平台管理员是全部可选节点，其他人是个人范围和同组织用户组范围的并集。</summary>
        public static async Task<HashSet<string>> ListCodesAsync(ISqlSugarClient db, SysUser user, string orgId, IEnumerable<SysOrg> orgs)
        {
            var selectable = OrganizationScopeNodes.Selectable(orgs, orgId);
            if (user.IsAdmin)
                return new HashSet<string>(selectable, StringComparer.OrdinalIgnoreCase);

            var granted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var links = await db.Queryable<SysUserOrg>()
                .Where(x => x.UserId == user.Id && x.OrgId == orgId && !x.IsDeleted)
                .ToListAsync();
            if (links.Count != 1)
                return granted;
            var personal = await db.Queryable<SysUserOrgScope>()
                .Where(x => x.UserOrgId == links[0].Id && !x.IsDeleted)
                .Select(x => x.NodeCode)
                .ToListAsync();
            foreach (var code in personal)
                if (!string.IsNullOrWhiteSpace(code)) granted.Add(code.Trim());

            var groupIds = await db.Queryable<SysUserGroupMember>()
                .Where(x => x.UserId == user.Id && !x.IsDeleted)
                .Select(x => x.GroupId)
                .ToListAsync();
            if (groupIds.Count > 0)
            {
                var groups = await db.Queryable<SysUserGroup>()
                    .Where(x => groupIds.Contains(x.Id) && x.OrgId == orgId && x.IsEnabled && !x.IsDeleted)
                    .Select(x => x.Id)
                    .ToListAsync();
                if (groups.Count > 0)
                {
                    var groupCodes = await db.Queryable<SysUserGroupScope>()
                        .Where(x => groups.Contains(x.GroupId) && !x.IsDeleted)
                        .Select(x => x.NodeCode)
                        .ToListAsync();
                    foreach (var code in groupCodes)
                        if (!string.IsNullOrWhiteSpace(code)) granted.Add(code.Trim());
                }
            }

            return new HashSet<string>(selectable.Where(code => granted.Contains(code)), StringComparer.OrdinalIgnoreCase);
        }
    }
}
