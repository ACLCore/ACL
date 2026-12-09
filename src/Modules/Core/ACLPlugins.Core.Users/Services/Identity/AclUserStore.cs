using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Data;
using Microsoft.AspNetCore.Identity;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services.Identity
{
    public sealed class AclUserStore :
        IUserStore<SysUser>,
        IUserPasswordStore<SysUser>,
        IUserSecurityStampStore<SysUser>,
        IUserLockoutStore<SysUser>,
        IUserEmailStore<SysUser>,
        IUserLoginStore<SysUser>,
        IUserAuthenticationTokenStore<SysUser>
    {
        public const string RefreshTokenProvider = "Refresh";
        public const string RefreshTokenName = "RefreshToken";

        private readonly ISqlSugarClient _db;
        private readonly IIdGenerator _ids;
        private readonly IRepository<SysUser> _users;
        private readonly IRepository<SysUserLogin> _logins;
        private readonly IRepository<SysUserToken> _tokens;

        public AclUserStore(
            ISqlSugarClient db,
            IIdGenerator ids,
            IRepository<SysUser> users,
            IRepository<SysUserLogin> logins,
            IRepository<SysUserToken> tokens)
        {
            _db = db;
            _ids = ids;
            _users = users;
            _logins = logins;
            _tokens = tokens;
        }

        public void Dispose() { }

        public async Task<IdentityResult> CreateAsync(SysUser user, CancellationToken cancellationToken)
        {
            if (user.Id == 0) user.Id = _ids.NewId<long>();
            if (string.IsNullOrEmpty(user.SecurityStamp)) user.SecurityStamp = Guid.NewGuid().ToString("N");

            var taken = await UniquenessQuery.IsTakenAsync<SysUser>(_db, u => u.UserCode == user.UserCode);
            if (taken)
            {
                return IdentityResult.Failed(new IdentityError
                {
                    Code = "DuplicateUserName",
                    Description = "用户账号不能重复"
                });
            }

            await _users.InsertAsync(user, cancellationToken);
            return IdentityResult.Success;
        }

        public async Task<IdentityResult> UpdateAsync(SysUser user, CancellationToken cancellationToken)
        {
            await _users.UpdateAsync(user, cancellationToken);
            return IdentityResult.Success;
        }

        public async Task<IdentityResult> DeleteAsync(SysUser user, CancellationToken cancellationToken)
        {
            await _db.Deleteable<SysUserOrg>().Where(x => x.UserId == user.Id).ExecuteCommandAsync();
            await _logins.HardDeleteAsync(l => l.UserId == user.Id, cancellationToken);
            await _tokens.HardDeleteAsync(t => t.UserId == user.Id, cancellationToken);
            await _users.DeleteAsync(user, cancellationToken);
            return IdentityResult.Success;
        }

        public Task<string> GetUserIdAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.Id.ToString());

        public Task<string?> GetUserNameAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult<string?>(user.UserCode);

        public Task SetUserNameAsync(SysUser user, string? userName, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(userName)) user.UserCode = userName;
            return Task.CompletedTask;
        }

        public Task<string?> GetNormalizedUserNameAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.UserCode?.ToUpperInvariant());

        public Task SetNormalizedUserNameAsync(SysUser user, string? normalizedName, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public async Task<SysUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
        {
            if (!long.TryParse(userId, out var id)) return null;
            return await _db.Queryable<SysUser>().InSingleAsync(id);
        }

        public async Task<SysUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(normalizedUserName)) return null;
            // 登录按用户名跨组织找人：走 AuthenticationService 登录入口显式开的系统会话，不再绕过滤器
            return await _db.Queryable<SysUser>()
                .FirstAsync(u => u.UserCode.ToUpper() == normalizedUserName);
        }

        public Task SetPasswordHashAsync(SysUser user, string? passwordHash, CancellationToken cancellationToken)
        {
            user.PasswordHash = passwordHash;
            return Task.CompletedTask;
        }

        public Task<string?> GetPasswordHashAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.PasswordHash);

        public Task<bool> HasPasswordAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(!string.IsNullOrEmpty(user.PasswordHash));

        public Task SetSecurityStampAsync(SysUser user, string stamp, CancellationToken cancellationToken)
        {
            user.SecurityStamp = stamp;
            return Task.CompletedTask;
        }

        public Task<string?> GetSecurityStampAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.SecurityStamp);

        public Task<DateTimeOffset?> GetLockoutEndDateAsync(SysUser user, CancellationToken cancellationToken)
        {
            if (!user.LockoutUntil.HasValue) return Task.FromResult<DateTimeOffset?>(null);
            var utc = DateTime.SpecifyKind(user.LockoutUntil.Value, DateTimeKind.Utc);
            return Task.FromResult<DateTimeOffset?>(new DateTimeOffset(utc));
        }

        public Task SetLockoutEndDateAsync(SysUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken)
        {
            user.LockoutUntil = lockoutEnd?.UtcDateTime;
            return Task.CompletedTask;
        }

        public Task<int> IncrementAccessFailedCountAsync(SysUser user, CancellationToken cancellationToken)
        {
            user.AccessFailedCount += 1;
            return Task.FromResult(user.AccessFailedCount);
        }

        public Task ResetAccessFailedCountAsync(SysUser user, CancellationToken cancellationToken)
        {
            user.AccessFailedCount = 0;
            return Task.CompletedTask;
        }

        public Task<int> GetAccessFailedCountAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.AccessFailedCount);

        public Task<bool> GetLockoutEnabledAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(true);

        public Task SetLockoutEnabledAsync(SysUser user, bool enabled, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetEmailAsync(SysUser user, string? email, CancellationToken cancellationToken)
        {
            user.Email = email;
            return Task.CompletedTask;
        }

        public Task<string?> GetEmailAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.Email);

        public Task<bool> GetEmailConfirmedAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(!string.IsNullOrEmpty(user.Email));

        public Task SetEmailConfirmedAsync(SysUser user, bool confirmed, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public async Task<SysUser?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(normalizedEmail)) return null;
            return await _db.Queryable<SysUser>()
                .FirstAsync(u => u.Email != null && u.Email.ToUpper() == normalizedEmail);
        }

        public Task<string?> GetNormalizedEmailAsync(SysUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.Email?.ToUpperInvariant());

        public Task SetNormalizedEmailAsync(SysUser user, string? normalizedEmail, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public async Task AddLoginAsync(SysUser user, UserLoginInfo login, CancellationToken cancellationToken)
        {
            await _logins.InsertAsync(new SysUserLogin
            {
                Id = _ids.NewId<long>(),
                UserId = user.Id,
                LoginProvider = login.LoginProvider.Trim(),
                ProviderKey = login.ProviderKey.Trim().ToLowerInvariant(), // 与 UserService.AddLoginAsync 一致
                ProviderDisplayName = login.ProviderDisplayName
            }, cancellationToken);
        }

        public async Task RemoveLoginAsync(SysUser user, string loginProvider, string providerKey, CancellationToken cancellationToken)
        {
            await _logins.HardDeleteAsync(
                l => l.UserId == user.Id && l.LoginProvider == loginProvider && l.ProviderKey == providerKey,
                cancellationToken);
        }

        public async Task<IList<UserLoginInfo>> GetLoginsAsync(SysUser user, CancellationToken cancellationToken)
        {
            var list = await _db.Queryable<SysUserLogin>().Where(l => l.UserId == user.Id).ToListAsync();
            return list.Select(l => new UserLoginInfo(l.LoginProvider, l.ProviderKey, l.ProviderDisplayName)).ToList();
        }

        public async Task<SysUser?> FindByLoginAsync(string loginProvider, string providerKey, CancellationToken cancellationToken)
        {
            var login = await _db.Queryable<SysUserLogin>()
                .FirstAsync(l => l.LoginProvider == loginProvider && l.ProviderKey == providerKey);
            if (login == null) return null;
            return await _db.Queryable<SysUser>().InSingleAsync(login.UserId);
        }

        public async Task SetTokenAsync(SysUser user, string loginProvider, string name, string? value, CancellationToken cancellationToken)
        {
            var existing = await _db.Queryable<SysUserToken>()
                .FirstAsync(t => t.UserId == user.Id && t.LoginProvider == loginProvider && t.Name == name);
            if (existing == null)
            {
                await _tokens.InsertAsync(new SysUserToken
                {
                    Id = _ids.NewId<long>(),
                    UserId = user.Id,
                    LoginProvider = loginProvider,
                    Name = name,
                    Value = value,
                    ExpireTime = loginProvider == RefreshTokenProvider ? DateTime.UtcNow.AddDays(14) : null
                }, cancellationToken);
                return;
            }

            existing.Value = value;
            if (loginProvider == RefreshTokenProvider)
            {
                existing.ExpireTime = DateTime.UtcNow.AddDays(14);
            }
            await _tokens.UpdateAsync(existing, cancellationToken);
        }

        public async Task RemoveTokenAsync(SysUser user, string loginProvider, string name, CancellationToken cancellationToken)
        {
            await _tokens.HardDeleteAsync(
                t => t.UserId == user.Id && t.LoginProvider == loginProvider && t.Name == name,
                cancellationToken);
        }

        public async Task<string?> GetTokenAsync(SysUser user, string loginProvider, string name, CancellationToken cancellationToken)
        {
            var token = await _db.Queryable<SysUserToken>()
                .FirstAsync(t => t.UserId == user.Id && t.LoginProvider == loginProvider && t.Name == name);
            if (token == null) return null;
            if (token.ExpireTime.HasValue && token.ExpireTime.Value < DateTime.UtcNow) return null;
            return token.Value;
        }

    }
}
