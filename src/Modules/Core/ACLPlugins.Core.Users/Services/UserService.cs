using ACLPlugins.Core.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Core.Users.Services.Identity;
using ACLPlugins.Core.Users.Services.Security;
using ACLPlugins.Data;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>
    /// 用户管理核心服务实现。
    /// 支撑安全戳轮换、账号到期拦截、多登录方式映射与生命周期事件钩子。
    /// </summary>
    public class UserService : IUserService
    {
        private readonly ISqlSugarClient _db;
        private readonly IRepository<SysUser> _users;
        private readonly IRepository<SysUserLogin> _logins;
        private readonly IEnumerable<IUserEventHandler> _eventHandlers;
        private readonly IPasswordPolicyProvider _policies;

        public UserService(
            ISqlSugarClient db,
            IRepository<SysUser> users,
            IRepository<SysUserLogin> logins,
            IEnumerable<IUserEventHandler>? eventHandlers = null,
            IPasswordPolicyProvider? settings = null)
        {
            _db = db;
            _users = users;
            _logins = logins;
            _eventHandlers = eventHandlers ?? Enumerable.Empty<IUserEventHandler>();
            _policies = settings ?? new StaticPasswordPolicyProvider();
        }

        public async Task<IUser?> GetByIdAsync(long id)
        {
            return await _db.Queryable<SysUser>().InSingleAsync(id);
        }

        public async Task<IUser?> GetByUserCodeAsync(string userCode)
        {
            if (string.IsNullOrWhiteSpace(userCode)) return null;
            return await _db.Queryable<SysUser>().FirstAsync(u => u.UserCode == userCode.Trim());
        }

        public async Task<IUser?> GetByEmailAsync(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return null;
            return await _db.Queryable<SysUser>().FirstAsync(u => u.Email == email.Trim());
        }

        public string HashPassword(string plainPassword)
            => PasswordHasher.HashPassword(plainPassword);

        public async Task<IUser?> GetByLoginAsync(string loginProvider, string providerKey)
        {
            if (string.IsNullOrWhiteSpace(loginProvider) || string.IsNullOrWhiteSpace(providerKey)) return null;

            var userLogin = await _db.Queryable<SysUserLogin>()
                .FirstAsync(l => l.LoginProvider == loginProvider && l.ProviderKey == providerKey);

            if (userLogin == null) return null;

            return await GetByIdAsync(userLogin.UserId);
        }

        private static readonly Assembly OwnerAssembly = typeof(UserService).Assembly;

        public async Task<ApiResponse<IUser>> CreateUserAsync(IUser user, string plainPassword)
        {
            if (string.IsNullOrWhiteSpace(user.UserCode))
            {
                return ApiResponse<IUser>.FailureLocalized(OwnerAssembly, "用户账号不能为空", "INVALID_USER_CODE");
            }

            var exists = await UniquenessQuery.IsTakenAsync<SysUser>(_db, u => u.UserCode == user.UserCode);
            if (exists)
            {
                return ApiResponse<IUser>.FailureLocalized(OwnerAssembly, "用户账号 '{0}' 已存在", "DUPLICATE_USER_CODE", user.UserCode);
            }

            var sysUser = user as SysUser ?? new SysUser
            {
                UserCode = user.UserCode,
                UserName = user.UserName ?? user.UserCode,
                Email = user.Email,
                IsEnabled = user.IsEnabled,
                IsAdmin = user.IsAdmin
            };

            if (sysUser.Id == 0)
            {
                sysUser.Id = EntityRuntime.NextLongId();
            }

            var weak = (await _policies.GetAsync()).ValidateLocalized(plainPassword);
            if (weak != null)
            {
                return ApiResponse<IUser>.Failure(weak, KnownErrorCodes.WeakPassword);
            }

            sysUser.PasswordHash = PasswordHasher.HashPassword(plainPassword);
            sysUser.PasswordChangedAt = DateTime.UtcNow;
            sysUser.SecurityStamp = Guid.NewGuid().ToString("N");

            await _users.InsertAsync(sysUser);

            foreach (var handler in _eventHandlers)
            {
                try { await handler.CreatedAsync(sysUser); } catch { }
            }

            return ApiResponse<IUser>.Success(sysUser);
        }

        public async Task<ApiResponse<bool>> UpdateUserAsync(IUser user)
        {
            if (user is SysUser sysUser)
            {
                await _users.UpdateAsync(sysUser);
            }

            foreach (var handler in _eventHandlers)
            {
                try { await handler.UpdatedAsync(user); } catch { }
            }

            return ApiResponse<bool>.Success(true);
        }

        public async Task<ApiResponse<bool>> ChangePasswordAsync(string userCode, string oldPassword, string newPassword)
        {
            var user = await _db.Queryable<SysUser>().FirstAsync(u => u.UserCode == userCode);
            if (user == null)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "用户不存在", "USER_NOT_FOUND");
            }

            if (!PasswordHasher.VerifyPassword(oldPassword, user.PasswordHash))
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "原密码错误", "INVALID_PASSWORD");
            }

            var policy = await _policies.GetAsync();
            var weak = policy.ValidateLocalized(newPassword);
            if (weak != null)
            {
                return ApiResponse<bool>.Failure(weak, KnownErrorCodes.WeakPassword);
            }

            if (await IsRecentlyUsedAsync(user, newPassword, policy.HistoryCount))
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "新密码不能与最近 {0} 次使用过的密码相同", KnownErrorCodes.PasswordReused, policy.HistoryCount);
            }

            // 本人改自己的密码（已验证原密码），不按“能管的用户”范围限制；改完即清“下次登录必须改密”
            using (ACLPlugins.Security.DataAuthContext.LoadAll("本人改自己的密码（已验证原密码），不按“能管的用户”范围限制；改完即清“下次登录必须改密”"))
            {
                await ReplacePasswordAsync(user, newPassword, mustChangePassword: false);
            }

            foreach (var handler in _eventHandlers)
            {
                try { await handler.PasswordChangedAsync(user); } catch { }
            }

            return ApiResponse<bool>.Success(true);
        }

        public Task<ApiResponse<bool>> ResetPasswordAsync(string userCode, string newPassword)
            => ResetPasswordAsync(userCode, newPassword, mustChangePassword: false);

        public async Task<ApiResponse<bool>> ResetPasswordAsync(string userCode, string newPassword, bool mustChangePassword)
        {
            var user = await _db.Queryable<SysUser>().FirstAsync(u => u.UserCode == userCode);
            if (user == null)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "用户不存在", "USER_NOT_FOUND");
            }

            // 管理员重置：校验复杂度，不校验历史（管理员不知道旧密码）。
            var weak = (await _policies.GetAsync()).ValidateLocalized(newPassword);
            if (weak != null)
            {
                return ApiResponse<bool>.Failure(weak, KnownErrorCodes.WeakPassword);
            }

            await ReplacePasswordAsync(user, newPassword, mustChangePassword);

            foreach (var handler in _eventHandlers)
            {
                try { await handler.PasswordChangedAsync(user); } catch { }
            }

            return ApiResponse<bool>.Success(true);
        }

        public async Task<ApiResponse<bool>> UnlockAsync(string userCode)
        {
            var user = await _db.Queryable<SysUser>()
                .Where(u => u.UserCode == userCode && u.IsDeleted == false)
                .FirstAsync();
            if (user == null)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "用户不存在", "USER_NOT_FOUND");
            }

            // 条件更新避免覆盖并发登录线程刚写入的失败次数或锁定时间。
            var affected = await _db.Updateable<SysUser>()
                .SetColumns(u => new SysUser
                {
                    LockoutUntil = null,
                    AccessFailedCount = 0
                })
                .Where(u => u.Id == user.Id
                    && u.LockoutUntil == user.LockoutUntil
                    && u.AccessFailedCount == user.AccessFailedCount)
                .ExecuteCommandAsync();

            if (affected != 1)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "用户状态已被其他操作修改，请刷新后重试", "USER_STATE_CHANGED");
            }

            user.LockoutUntil = null;
            user.AccessFailedCount = 0;

            foreach (var handler in _eventHandlers)
            {
                try { await handler.UpdatedAsync(user); } catch { }
            }

            return ApiResponse<bool>.Success(true);
        }

        /// <summary>新密码是否命中当前密码或最近 N-1 条历史密码（N 含当前密码）。</summary>
        private async Task<bool> IsRecentlyUsedAsync(SysUser user, string newPassword, int historyCount)
        {
            if (historyCount <= 0) return false;
            if (!string.IsNullOrEmpty(user.PasswordHash) && PasswordHasher.VerifyPassword(newPassword, user.PasswordHash)) return true;
            if (historyCount == 1) return false;

            List<SysUserPasswordHistory> recent;
            try
            {
                recent = await _db.Queryable<SysUserPasswordHistory>()
                    .Where(h => h.UserId == user.Id)
                    .OrderBy(h => h.RetiredAt, OrderByType.Desc)
                    .OrderBy(h => h.Id, OrderByType.Desc)
                    .Take(historyCount - 1)
                    .ToListAsync();
            }
            catch
            {
                return false; // 历史表未建：只校验当前密码
            }
            return recent.Any(h => PasswordHasher.VerifyPassword(newPassword, h.PasswordHash));
        }

        /// <summary>换密码：旧哈希进历史表，写新哈希、改密时间与“下次登录必须改密”标记，轮换安全戳让旧 Token 失效。</summary>
        private async Task ReplacePasswordAsync(SysUser user, string newPassword, bool mustChangePassword)
        {
            var now = DateTime.UtcNow;
            await RecordPasswordHistoryAsync(_db, user.Id, user.PasswordHash, now);

            user.PasswordHash = PasswordHasher.HashPassword(newPassword);
            user.PasswordChangedAt = now;
            user.MustChangePassword = mustChangePassword;
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            await _users.UpdateAsync(user);
            ACLPlugins.Abstractions.Security.AuthorizationChanges.Notify(); // 安全戳已轮换：本进程的请求级授权快照立即作废
        }

        public async Task<ApiResponse<string>> RefreshSecurityStampAsync(string userCode)
        {
            var user = await _db.Queryable<SysUser>().FirstAsync(u => u.UserCode == userCode);
            if (user == null)
            {
                return ApiResponse<string>.FailureLocalized(OwnerAssembly, "用户不存在", "USER_NOT_FOUND");
            }

            var newStamp = Guid.NewGuid().ToString("N");
            user.SecurityStamp = newStamp;

            await _users.UpdateAsync(user);
            ACLPlugins.Abstractions.Security.AuthorizationChanges.Notify(); // 安全戳已轮换：本进程的请求级授权快照立即作废

            foreach (var handler in _eventHandlers)
            {
                try { await handler.ForceLoggedOutAsync(user); } catch { }
            }

            return ApiResponse<string>.Success(newStamp);
        }

        public async Task<ApiResponse<bool>> SetExpirationAsync(string userCode, DateTime? expireTime)
        {
            var user = await _db.Queryable<SysUser>().FirstAsync(u => u.UserCode == userCode);
            if (user == null)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "用户不存在", "USER_NOT_FOUND");
            }

            user.ExpireTime = expireTime;
            // 若设为已过期，立即轮换安全戳踢下线
            if (expireTime.HasValue && expireTime.Value <= DateTime.UtcNow)
            {
                user.SecurityStamp = Guid.NewGuid().ToString("N");
            }

            await _users.UpdateAsync(user);
            ACLPlugins.Abstractions.Security.AuthorizationChanges.Notify(); // 到期时间变了：本进程的请求级授权快照立即作废

            if (expireTime.HasValue && expireTime.Value <= DateTime.UtcNow)
            {
                foreach (var handler in _eventHandlers)
                {
                    try { await handler.ExpiredAsync(user); } catch { }
                }
            }

            return ApiResponse<bool>.Success(true);
        }

        public async Task<bool> ValidateSecurityStampAndExpiryAsync(string userCode, string tokenSecurityStamp)
        {
            if (string.IsNullOrWhiteSpace(userCode) || string.IsNullOrWhiteSpace(tokenSecurityStamp)) return false;

            var user = await _db.Queryable<SysUser>().FirstAsync(u => u.UserCode == userCode);
            if (user == null || !user.IsEnabled) return false;

            // 1. 校验账号是否强制到期
            if (user.ExpireTime.HasValue && DateTime.UtcNow > user.ExpireTime.Value)
            {
                return false;
            }

            // 2. 比对安全戳：与刷新、切组织同一规则，用户没有安全戳也拒绝
            if (!SessionStamp.Matches(user, tokenSecurityStamp))
            {
                return false;
            }

            return true;
        }

        /// <summary>旧密码哈希进历史表（改密、重置、用户页改密共用）。历史表未建时不阻断改密。</summary>
        public static async Task RecordPasswordHistoryAsync(ISqlSugarClient db, long userId, string? oldHash, DateTime retiredAt)
        {
            if (string.IsNullOrEmpty(oldHash)) return;
            try
            {
                await db.Insertable(new SysUserPasswordHistory
                {
                    Id = EntityRuntime.NextLongId(),
                    UserId = userId,
                    PasswordHash = oldHash,
                    RetiredAt = retiredAt
                }).ExecuteCommandAsync();
            }
            catch
            {
                // 历史表未建时不阻断改密
            }
        }

        public async Task<ApiResponse<bool>> AddLoginAsync(long userId, string loginProvider, string providerKey, string? displayName)
        {
            // 绑定键统一去空格、转小写：登录时输入会被规范成小写再匹配，存的大小写不一致就匹配不上。
            loginProvider = (loginProvider ?? string.Empty).Trim();
            providerKey = (providerKey ?? string.Empty).Trim().ToLowerInvariant();
            if (loginProvider.Length == 0 || providerKey.Length == 0)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "登录提供方和账号不能为空", KnownErrorCodes.InvalidInput);
            }
            var exists = await _db.Queryable<SysUserLogin>()
                .AnyAsync(l => l.LoginProvider == loginProvider && l.ProviderKey == providerKey);

            if (exists)
            {
                return ApiResponse<bool>.FailureLocalized(OwnerAssembly, "该第三方凭证已被其他账号绑定", "DUPLICATE_LOGIN");
            }

            var userLogin = new SysUserLogin
            {
                Id = EntityRuntime.NextLongId(),
                UserId = userId,
                LoginProvider = loginProvider,
                ProviderKey = providerKey,
                ProviderDisplayName = displayName
            };

            await _logins.InsertAsync(userLogin);
            return ApiResponse<bool>.Success(true);
        }

        public async Task<ApiResponse<bool>> RemoveLoginAsync(long userId, string loginProvider, string providerKey)
        {
            await _logins.HardDeleteAsync(l =>
                l.UserId == userId && l.LoginProvider == loginProvider && l.ProviderKey == providerKey);

            return ApiResponse<bool>.Success(true);
        }

        public async Task<List<UserLoginInfo>> GetLoginsAsync(long userId)
        {
            var list = await _db.Queryable<SysUserLogin>().Where(l => l.UserId == userId).ToListAsync();
            return list.Select(l => new UserLoginInfo
            {
                LoginProvider = l.LoginProvider,
                ProviderKey = l.ProviderKey,
                ProviderDisplayName = l.ProviderDisplayName
            }).ToList();
        }
    }
}
