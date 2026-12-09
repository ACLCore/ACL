using System;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services.Identity
{
    public static class AclIdentityFactory
    {
        public static IdentityOptions CreateOptions()
        {
            return new IdentityOptions
            {
                // UserCode 可能含中文、空格：不限制字符，否则 UpdateAsync 校验失败，失败次数/锁定时间都存不进去。
                User = { RequireUniqueEmail = false, AllowedUserNameCharacters = string.Empty },
                Lockout =
                {
                    AllowedForNewUsers = true,
                    MaxFailedAccessAttempts = 5,
                    DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5)
                },
                Password =
                {
                    RequiredLength = 6,
                    RequireDigit = false,
                    RequireLowercase = false,
                    RequireUppercase = false,
                    RequireNonAlphanumeric = false
                }
            };
        }

        /// <summary>进程里唯一的 ID 生成器（启动时按 IdGenerator:WorkerId 建立的那一个）；未初始化时拒绝，不私建 workerId 0 的生成器。</summary>
        private static IIdGenerator ProcessIds()
            => EntityRuntime.IdGenerator
               ?? throw new InvalidOperationException("ID 生成器未初始化：启动时须按 IdGenerator:WorkerId 注册（AddGlobalSqlSugarClient）。");

        public static AclUserStore CreateUserStore(ISqlSugarClient db, IIdGenerator? idGenerator = null)
        {
            var ids = idGenerator ?? ProcessIds();
            return new AclUserStore(
                db,
                ids,
                new SqlSugarRepository<SysUser>(db),
                new SqlSugarRepository<SysUserLogin>(db),
                new SqlSugarRepository<SysUserToken>(db));
        }


        public static UserManager<SysUser> CreateUserManager(ISqlSugarClient db, IIdGenerator? idGenerator = null)
        {
            var services = new ServiceCollection().BuildServiceProvider();
            return new UserManager<SysUser>(
                CreateUserStore(db, idGenerator),
                Microsoft.Extensions.Options.Options.Create(CreateOptions()),
                new AclPasswordHasher(),
                new IUserValidator<SysUser>[] { new UserValidator<SysUser>() }, // 与宿主 AddIdentityCore 一致
                Array.Empty<IPasswordValidator<SysUser>>(),
                new UpperInvariantLookupNormalizer(),
                new IdentityErrorDescriber(),
                services,
                NullLogger<UserManager<SysUser>>.Instance);
        }
    }
}
