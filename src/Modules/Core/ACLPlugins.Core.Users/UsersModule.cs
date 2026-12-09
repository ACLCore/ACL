using ACL.SharedEntities;
using ACLPlugins.Abstractions;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Commands;
using ACLPlugins.Core;
using ACLPlugins.Core.Users.Services;
using ACLPlugins.Core.Users.Services.Identity;
using ACLPlugins.Content;
using ACLPlugins.Core.Users.Services.Security;
using ACLPlugins.Data.Operations.Pipeline;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Users
{
    /// <summary>
    /// 用户与认证模块：实现 IUserService / IAuthenticationService，注册 Identity 存储。
    /// 内核只依赖这些接口；替换本插件目录即可换掉用户体系。
    /// </summary>
    public class UsersModule : ModuleStartup
    {
        public override int Order => 2;

        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IAppResourceProvider, UsersAppResources>();
            AddMenuRegistrar<UsersMenuRegistrar>(services);
            services.AddIdentityCore<SysUser>(options =>
                {
                    var defaults = AclIdentityFactory.CreateOptions();
                    options.User = defaults.User;
                    options.Lockout = defaults.Lockout;
                    options.Password = defaults.Password;
                })
                .AddUserStore<AclUserStore>()
                .AddSignInManager()
                .AddDefaultTokenProviders();
            services.AddScoped<IPasswordHasher<SysUser>, AclPasswordHasher>();




            services.AddScoped<AclUserStore>();
            services.AddSingleton(sp => new CryptoChallengeService(sp.GetRequiredService<IConfiguration>()));
            services.AddContentPart<PasswordPolicySettings>().AsSiteSettings("登录安全", "密码长度、锁定与历史");
            services.AddScoped<IPasswordPolicyProvider, SiteSettingsPasswordPolicyProvider>();
            // 登录日志订阅登录事件；外部登录提供方（如 AD）由各自插件注册 IExternalLoginProvider。
            services.AddScoped<ILoginEventHandler, LoginLogEventHandler>();
            services.AddScoped<IAuthenticationService, AuthenticationService>();
            services.AddScoped<AuthenticationService>();
            services.AddScoped<IUserService, UserService>();
            services.AddScoped<IUserEventHandler, DefaultUserAuditHandler>();
            services.AddScoped<ISaveMiddleware, PasswordHashMiddleware>();
            services.AddCommandHandler<Commands.AddUserOrgsHandler>();

            services.AddCommandHandler<Commands.AddUserOrgScopesHandler>();
            services.AddCommandHandler<Commands.AddUserToGroupsHandler>();
            services.AddCommandHandler<Commands.ResetUserPasswordHandler>();
            services.AddCommandHandler<Commands.UnlockUserHandler>();
        }

        public override void Configure(IServiceProvider serviceProvider)
        {
            IdentityBootstrap.EnsureAdminAsync(serviceProvider).GetAwaiter().GetResult();
        }
    }
}
