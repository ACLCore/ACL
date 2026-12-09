using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>用户管理。</summary>
    public interface IUserService
    {
        Task<IUser?> GetByIdAsync(long id);
        Task<IUser?> GetByUserCodeAsync(string userCode);
        Task<IUser?> GetByEmailAsync(string email);
        Task<IUser?> GetByLoginAsync(string loginProvider, string providerKey);

        Task<ApiResponse<IUser>> CreateUserAsync(IUser user, string plainPassword);
        Task<ApiResponse<bool>> UpdateUserAsync(IUser user);
        Task<ApiResponse<bool>> ChangePasswordAsync(string userCode, string oldPassword, string newPassword);
        Task<ApiResponse<bool>> ResetPasswordAsync(string userCode, string newPassword);

        /// <summary>
        /// 管理员重置密码。<paramref name="mustChangePassword"/> 为 true 时该用户下次登录必须先改密才能进系统。
        /// </summary>
        Task<ApiResponse<bool>> ResetPasswordAsync(string userCode, string newPassword, bool mustChangePassword);

        /// <summary>
        /// 管理员解锁：清除登录失败锁定（LockoutUntil）与连续失败计数。
        /// </summary>
        Task<ApiResponse<bool>> UnlockAsync(string userCode);

        string HashPassword(string plainPassword);

        /// <summary>
        /// 轮换用户的 SecurityStamp（使该用户所有现有 Token 瞬间失效，实现强制踢下线）
        /// </summary>
        Task<ApiResponse<string>> RefreshSecurityStampAsync(string userCode);

        /// <summary>
        /// 设置用户账号强制到期时间
        /// </summary>
        Task<ApiResponse<bool>> SetExpirationAsync(string userCode, DateTime? expireTime);

        /// <summary>
        /// 校验 Token 中的 SecurityStamp 是否仍然有效且账号未过期
        /// </summary>
        Task<bool> ValidateSecurityStampAndExpiryAsync(string userCode, string tokenSecurityStamp);

        /// <summary>
        /// 绑定第三方/外部登录凭据
        /// </summary>
        Task<ApiResponse<bool>> AddLoginAsync(long userId, string loginProvider, string providerKey, string? displayName);

        /// <summary>
        /// 解绑第三方/外部登录凭据
        /// </summary>
        Task<ApiResponse<bool>> RemoveLoginAsync(long userId, string loginProvider, string providerKey);

        /// <summary>
        /// 获取用户绑定的所有外部登录凭据
        /// </summary>
        Task<List<UserLoginInfo>> GetLoginsAsync(long userId);
    }
}
