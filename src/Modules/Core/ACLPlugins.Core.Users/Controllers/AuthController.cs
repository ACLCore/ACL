using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Security;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Users.Services;
using ACLPlugins.Core.Users.Services.Identity;
using ACLPlugins.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Users.Controllers
{
    /// <summary>
    /// 登录、刷新、切组织、当前用户与菜单。
    /// </summary>
    [ApiRoute(BasePath = "/api/auth", Name = "Auth", Description = "统一身份认证端点")]
    public class AuthController : ApiEndpoint
    {
        private ISqlSugarClient? _db;
        private ISqlSugarClient Db => _db ??= GetService<ISqlSugarClient>();

        private IJwtTokenService? _jwtService;
        private IJwtTokenService JwtService => _jwtService ??= FindService<IJwtTokenService>()
            ?? throw new InvalidOperationException("IJwtTokenService 未注册。");

        private CryptoChallengeService? _challengeService;
        private CryptoChallengeService ChallengeService => _challengeService ??= FindService<CryptoChallengeService>()
            ?? throw new InvalidOperationException("CryptoChallengeService 未注册。");

        private ICurrentUserService? CurrentUser => ServiceProvider?.GetService<ICurrentUserService>();

        private string? SessionUserCode =>
            FirstNonEmpty(
                CurrentUser?.UserId,
                User?.FindFirst("UserCode")?.Value,
                User?.FindFirst(ClaimTypes.Name)?.Value,
                UserName);

        private static string? FirstNonEmpty(params string?[] values)
        {
            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
            return null;
        }

        public AuthController() { }

        /// <summary>登录前挑战公钥与会话凭证。</summary>
        [ApiFunction(Route = "/challenge", Method = "GET", Description = "获取登录前置挑战公钥与会话凭证", AllowAnonymous = true)]
        public ApiResponse<object> GetLoginChallenge(string? userName)
        {
            userName = userName?.Trim() ?? "anonymous";
            var (publicKeyXml, encryptedSessionId) = ChallengeService.GenerateChallenge(userName);

            return Ok<object>(new
            {
                encryptionKey = publicKeyXml,
                encryptedSessionId
            });
        }

        /// <summary>用 RefreshToken 换新的访问令牌，会话 OrgId 保持不变。</summary>
        [ApiFunction(Route = "/refresh", Method = "POST", Description = "使用 RefreshToken 刷新访问令牌", AllowAnonymous = true)]
        public async Task<ApiResponse<object>> RefreshToken(JsonElement payload)
        {
            // 刷新时还没有当前用户（匿名入口），要按令牌查用户、换令牌：显式开系统会话，和登录一致。
            using var system = ACLPlugins.Security.DataAuthContext.LoadAll("刷新时还没有当前用户（匿名入口），要按令牌查用户、换令牌：显式开系统会话，和登录一致。");
            string? refreshToken = null;
            if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("refreshToken", out var rt))
            {
                refreshToken = rt.GetString();
            }

            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return Fail<object>("缺少 refreshToken", KnownErrorCodes.Unauthenticated);
            }

            // 会话组织从刷新会话恢复（匿名入口没有当前用户），并重新校验成员资格
            var redeemed = await RefreshSessionService.RedeemAsync(Db, refreshToken);
            if (redeemed == null)
            {
                return Fail<object>("刷新令牌无效、已过期或会话组织已不可用", KnownErrorCodes.Unauthenticated);
            }

            var (session, newRefresh) = redeemed.Value;
            var user = session.User;
            var sessionOrgId = session.OrgId;
            var roles = await UserOrganizationRoles.CodesAsync(Db, user.Id, sessionOrgId);

            var sessionEnterpriseId = await UserOrgLookup.ResolveEnterpriseIdAsync(Db, sessionOrgId);
            var newToken = JwtService.GenerateToken(user, roles, sessionOrgId, sessionEnterpriseId, session.NodeCode, session.NodeType);
            WriteSessionHeaders(sessionOrgId, sessionEnterpriseId);

            return Ok<object>(new
            {
                accessToken = newToken,
                refreshToken = newRefresh,
                currentOrgId = sessionOrgId,
                currentEnterpriseId = sessionEnterpriseId,
                nodeCode = session.NodeCode,
                nodeType = session.NodeType,
                token = newToken
            });
        }

        /// <summary>切换会话组织和可选节点。不修改个人默认组织。</summary>
        [ApiFunction(Route = "/switch-org", Method = "POST", Description = "切换当前会话组织上下文", CheckPermission = false)]
        public async Task<ApiResponse<object>> SwitchOrg(string targetOrgId, string? targetNodeCode = null)
        {
            var userCode = SessionUserCode;
            if (string.IsNullOrEmpty(userCode)) return Fail<object>("未登录", KnownErrorCodes.Unauthenticated);
            var user = await Db.Queryable<SysUser>().Where(u => u.UserCode == userCode).FirstAsync();
            if (user == null) return Fail<object>("会话无效", KnownErrorCodes.Unauthenticated);
            // 切组织会签发新令牌：旧会话（改密、强制下线后安全戳已轮换）不能借此续命
            if (!user.IsEnabled
                || !SessionStamp.Matches(user, User?.FindFirst("SecurityStamp")?.Value))
                return Fail<object>("会话已失效，请重新登录", KnownErrorCodes.Unauthenticated);

            var orgId = targetOrgId?.Trim();
            if (string.IsNullOrWhiteSpace(orgId))
            {
                return Fail<object>("组织编码不能为空", KnownErrorCodes.InvalidInput);
            }

            if (!await SessionOrgPolicy.CanUseAsync(Db, user, orgId))
            {
                return user.IsAdmin
                    ? Fail<object>("目标组织不存在、已停用或是部门", KnownErrorCodes.InvalidInput)
                    : Fail<object>("无权切换到该组织", KnownErrorCodes.Forbidden);
            }

            var nodeCode = string.IsNullOrWhiteSpace(targetNodeCode) ? null : targetNodeCode.Trim();
            var node = await SessionContextPolicy.AllowAsync(Db, user, orgId, nodeCode);
            if (!node.Allowed)
                return Fail<object>("无权切换到该节点", KnownErrorCodes.Forbidden);

            var roles = await UserOrganizationRoles.CodesAsync(Db, user.Id, orgId);
            var enterpriseId = await UserOrgLookup.ResolveEnterpriseIdAsync(Db, orgId);
            using (ACLPlugins.Security.DataAuthContext.LoadAll("切组织：更新本用户刷新会话的组织和节点"))
            {
                await RefreshSessionService.SwitchOrgAsync(Db, user.Id, orgId, nodeCode, node.NodeType);
            }
            var newToken = JwtService.GenerateToken(user, roles, orgId, enterpriseId, nodeCode, node.NodeType);
            var orgItems = await UserOrgLookup.ListOrgsAsync(Db, user.Id);
            var orgIds = orgItems.Select(o => o.OrgCode).ToList();
            var targetOrgObj = orgItems.FirstOrDefault(o => string.Equals(o.OrgCode, orgId, StringComparison.OrdinalIgnoreCase));
            var targetOrgName = targetOrgObj?.OrgName
                ?? (await Db.Queryable<SysOrg>().Where(o => o.OrgCode == orgId).Select(o => o.OrgName).FirstAsync())
                ?? orgId;
            var nodeName = nodeCode == null ? null
                : await Db.Queryable<SysOrg>().Where(o => o.OrgCode == nodeCode).Select(o => o.OrgName).FirstAsync();

            if (HttpContext != null)
            {
                AuthCookieHelper.SetAccessToken(HttpContext, newToken);
            }
            WriteSessionHeaders(orgId, enterpriseId);

            return Ok<object>(new
            {
                accessToken = newToken,
                currentOrgId = orgId,
                currentEnterpriseId = enterpriseId,
                nodeCode,
                nodeType = node.NodeType,
                nodeName,
                orgName = targetOrgName,
                orgIds,
                availableOrgs = orgItems.Select(o => new
                {
                    orgCode = o.OrgCode,
                    orgName = o.OrgName,
                    orgType = o.OrgType,
                    orgTypeName = o.OrgTypeName,
                    isDefault = o.IsDefault,
                    scopeNodes = o.ScopeNodes.Select(MapScopeNode).ToList()
                }).ToList(),
                token = newToken
            });
        }

        /// <summary>将 Bearer 访问令牌写入 HttpOnly Cookie，供 Blazor / JwtBearer 共用身份。</summary>
        [ApiFunction(Route = "/session-cookie", Method = "POST", Description = "写入会话 Cookie", AllowAnonymous = true)]
        public ApiResponse<bool> SetSessionCookie()
        {
            if (HttpContext == null)
            {
                return Fail<bool>("无 HTTP 上下文", KnownErrorCodes.ServiceUnavailable);
            }

            var authHeader = HttpContext.Request.Headers.Authorization.ToString();
            if (string.IsNullOrWhiteSpace(authHeader)
                || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return Fail<bool>("缺少访问令牌", KnownErrorCodes.Unauthenticated);
            }

            var token = authHeader["Bearer ".Length..].Trim();
            if (string.IsNullOrWhiteSpace(token))
            {
                return Fail<bool>("缺少访问令牌", KnownErrorCodes.Unauthenticated);
            }

            var principal = JwtService.ValidateToken(token);
            if (principal == null)
            {
                return Fail<bool>("访问令牌无效", KnownErrorCodes.Unauthenticated);
            }

            AuthCookieHelper.SetAccessToken(HttpContext, token);
            WriteSessionHeaders(
                principal.FindFirst(JwtAuthDefaults.OrgIdClaim)?.Value,
                principal.FindFirst(JwtAuthDefaults.EnterpriseIdClaim)?.Value);
            return Ok(true);
        }

        /// <summary>登出：清理当前用户权限缓存并注销刷新令牌。</summary>
        [ApiFunction(Route = "/logout", Method = "POST", Description = "登出当前会话", AllowAnonymous = true, CheckPermission = false)]
        public async Task<ApiResponse<bool>> Logout()
        {
            var userCode = SessionUserCode;
            if (!string.IsNullOrWhiteSpace(userCode))
            {
                CurrentUser?.InvalidatePermissions(userCode);

                var isNumericId = long.TryParse(userCode, out var parsedUid) && parsedUid > 0;
                using (ACLPlugins.Security.DataAuthContext.LoadAll("登出：按当前会话身份吊销本用户刷新令牌"))
                {
                    var user = await Db.Queryable<SysUser>()
                        .Where(u => u.UserCode == userCode || (isNumericId && u.Id == parsedUid))
                        .FirstAsync();
                    if (user != null)
                    {
                        await RefreshSessionService.RevokeAsync(Db, user.Id);
                    }
                }
            }

            AuthCookieHelper.ClearAccessToken(HttpContext);
            return Ok(true);
        }

        /// <summary>当前登录用户与已授予权限。</summary>
        [ApiFunction(Route = "/current-user", Method = "GET", Description = "获取当前登录用户基本信息与全部权限点", CheckPermission = false)]
        public async Task<ApiResponse<object>> GetCurrentUserInfo()
        {
            var userId = SessionUserCode;
            if (string.IsNullOrEmpty(userId))
            {
                return Fail<object>("未登录", KnownErrorCodes.Unauthenticated);
            }

            var isNumericId = long.TryParse(userId, out var parsedUid);

            var user = await Db.Queryable<SysUser>()
                .Where(u => u.UserCode == userId || (isNumericId && u.Id == parsedUid))
                .FirstAsync();

            if (user == null)
            {
                return Fail<object>("会话无效", KnownErrorCodes.Unauthenticated);
            }

            var permissions = CurrentUser != null
                ? await CurrentUser.GetGrantedPermissionsAsync()
                : new HashSet<string>();
            if (user.IsAdmin)
            {
                permissions.Add("*");
            }

            var effectiveRoleIds = (await UserOrganizationRoles.LoadLinksAsync(Db, user.Id, CurrentUser?.OrgId)).Select(x => x.RoleId).Distinct().ToList();
            var roles = effectiveRoleIds.Count == 0 ? new List<string>() : await Db.Queryable<SysRole>()
                .Where(x => effectiveRoleIds.Contains(x.Id)).Select(x => x.RoleName).ToListAsync();

            var orgItems = await UserOrgLookup.ListOrgsAsync(Db, user.Id);
            var orgIds = orgItems.Select(o => o.OrgCode).ToList();
            var currentOrgCode = CurrentUser?.OrgId;
            // 当前组织来自令牌；无组织的配置会话不能仅在界面上伪装成第一个组织。
            if (string.IsNullOrWhiteSpace(currentOrgCode) || !orgIds.Contains(currentOrgCode, StringComparer.OrdinalIgnoreCase))
                currentOrgCode = string.Empty;
            var currentOrgObj = orgItems.FirstOrDefault(o => string.Equals(o.OrgCode, currentOrgCode, StringComparison.OrdinalIgnoreCase));
            var currentOrgName = currentOrgObj?.OrgName ?? currentOrgCode;

            return Ok<object>(new
            {
                userId = user.Id.ToString(),
                userCode = user.UserCode,
                userName = user.UserName,
                email = user.Email,
                phone = user.Phone,
                orgId = currentOrgCode,
                orgName = currentOrgName,
                nodeCode = CurrentUser?.NodeCode,
                nodeType = CurrentUser?.NodeType,
                orgIds,
                availableOrgs = orgItems.Select(o => new
                {
                    orgCode = o.OrgCode,
                    orgName = o.OrgName,
                    orgType = o.OrgType,
                    orgTypeName = o.OrgTypeName,
                    isDefault = o.IsDefault,
                    scopeNodes = o.ScopeNodes.Select(MapScopeNode).ToList()
                }).ToList(),
                isAdmin = user.IsAdmin,
                roles,
                permissions = permissions.ToList()
            });
        }

        /// <summary>当前用户已授权的菜单树。</summary>
        [ApiFunction(Route = "/menus", Method = "GET", Description = "获取当前用户已授权的动态菜单树", CheckPermission = false)]
        public async Task<ApiResponse<object>> GetAuthorizedMenus()
        {
            var userId = SessionUserCode;
            if (string.IsNullOrEmpty(userId))
            {
                return Fail<object>("未登录", KnownErrorCodes.Unauthenticated);
            }

            var catalogAdmin = FindService<IModuleCatalogAdmin>();
            if (catalogAdmin == null)
            {
                return Fail<object>("模块目录服务未注册（需要 Core.Foundation）", KnownErrorCodes.ServiceUnavailable);
            }

            var tree = await catalogAdmin.GetTreeAsync();

            var grantedPerms = CurrentUser != null
                ? await CurrentUser.GetGrantedPermissionsAsync()
                : new HashSet<string>();

            var isNumericId = long.TryParse(userId, out var parsedUid);
            var sessionUser = await Db.Queryable<SysUser>()
                .Where(u => u.UserCode == userId || (isNumericId && u.Id == parsedUid))
                .FirstAsync();
            if (sessionUser == null)
            {
                return Fail<object>("会话无效", KnownErrorCodes.Unauthenticated);
            }

            if (sessionUser.IsAdmin)
            {
                grantedPerms.Add("*");
            }

            bool isAdmin = sessionUser.IsAdmin
                || (CurrentUser?.IsAdmin ?? false)
                || PermissionCodes.GrantedContains(grantedPerms, "*");

            var authorizedModules = AuthorizedMenuComposer.Compose(tree, grantedPerms, isAdmin);
            return Ok<object>(authorizedModules);
        }

        /// <summary>修改当前用户密码。</summary>
        [ApiFunction(Route = "/change-password", Method = "POST", Description = "修改密码", CheckPermission = false)]
        public async Task<ApiResponse<object>> ChangePassword(JsonElement payload)
        {
            string? oldPassword = null;
            string? newPassword = null;

            if (payload.ValueKind == JsonValueKind.Object)
            {
                if (payload.TryGetProperty("oldPassword", out var op)) oldPassword = op.GetString();
                if (payload.TryGetProperty("newPassword", out var np)) newPassword = np.GetString();
            }

            if (string.IsNullOrWhiteSpace(oldPassword) || string.IsNullOrWhiteSpace(newPassword))
            {
                return Fail<object>("原密码和新密码均不能为空", KnownErrorCodes.InvalidInput);
            }

            // 长度、复杂度、历史由 IUserService.ChangePasswordAsync 按系统参数统一校验。
            var userCode = SessionUserCode;
            if (string.IsNullOrEmpty(userCode))
            {
                return Fail<object>("未获取到当前登录用户身份", KnownErrorCodes.Unauthenticated);
            }

            var user = await Db.Queryable<SysUser>()
                .Where(u => u.UserCode == userCode)
                .FirstAsync();

            if (user == null)
            {
                return Fail<object>("用户不存在", KnownErrorCodes.UserNotFound);
            }

            var userService = FindService<ACLPlugins.Abstractions.Security.IUserService>();
            if (userService == null)
            {
                return Fail<object>("用户服务不可用", KnownErrorCodes.ServerError);
            }

            var changed = await userService.ChangePasswordAsync(userCode, oldPassword, newPassword);
            if (!changed.IsSuccess)
            {
                return ApiResponse<object>.Failure(changed.ErrorMessage, changed.ErrorCode);
            }

            return Ok<object>(new { message = ACLPlugins.Abstractions.Localization.UiText.T(GetType().Assembly, "密码修改成功，请重新登录") });
        }

        /// <summary>把本次签发的组织、企业写到响应头，供浏览器登录和后续换令牌读取。统一存/写纯数字 ID 或纯 ASCII 标识。</summary>
        private void WriteSessionHeaders(string? orgId, string? enterpriseId)
        {
            if (HttpContext == null) return;
            try
            {
                if (!string.IsNullOrWhiteSpace(orgId))
                {
                    // 统一直接存/写 ID：如果是纯数字或纯 ASCII 直接写入，非 ASCII 做 URL 转义保底
                    var raw = orgId.Trim();
                    HttpContext.Response.Headers[AclHttpHeaders.OrgId] = raw.Any(c => c > 127) ? Uri.EscapeDataString(raw) : raw;
                }
                if (!string.IsNullOrWhiteSpace(enterpriseId))
                {
                    var rawEnt = enterpriseId.Trim();
                    HttpContext.Response.Headers[AclHttpHeaders.EnterpriseId] = rawEnt.Any(c => c > 127) ? Uri.EscapeDataString(rawEnt) : rawEnt;
                }
            }
            catch {}
        }

        /// <summary>递归映射 UserOrgScopeNode 为匿名对象（含 children），用于 JSON 序列化。</summary>
        private static object MapScopeNode(UserOrgScopeNode sn) => new
        {
            nodeCode = sn.NodeCode,
            nodeName = sn.NodeName,
            nodeType = sn.NodeType,
            nodeTypeName = sn.NodeTypeName,
            nodeId = sn.NodeId.ToString(),
            children = sn.Children.Select(MapScopeNode).ToList()
        };
    }
}
