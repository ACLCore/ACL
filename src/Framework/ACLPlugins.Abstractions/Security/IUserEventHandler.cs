using System.Threading.Tasks;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>
    /// 用户生命周期事件钩子接口。
    /// 允许其他业务插件解耦监听用户创建、登录、改密、账号到期、强制下线等事件。
    /// </summary>
    public interface IUserEventHandler
    {
        Task CreatedAsync(IUser user) => Task.CompletedTask;
        Task UpdatedAsync(IUser user) => Task.CompletedTask;
        Task PasswordChangedAsync(IUser user) => Task.CompletedTask;
        Task LoggedInAsync(IUser user, string loginProvider) => Task.CompletedTask;
        Task ForceLoggedOutAsync(IUser user) => Task.CompletedTask;
        Task ExpiredAsync(IUser user) => Task.CompletedTask;
    }
}
