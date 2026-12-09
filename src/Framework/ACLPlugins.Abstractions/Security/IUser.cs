using System;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>系统用户。与具体 ORM 实体解耦。</summary>
    public interface IUser
    {
        long Id { get; set; }
        string UserCode { get; set; }
        string? UserName { get; set; }
        string? Email { get; set; }
        bool IsEnabled { get; set; }
        bool IsAdmin { get; set; }
        string? SecurityStamp { get; set; }
        DateTime? ExpireTime { get; set; }
    }

    /// <summary>
    /// 第三方外部登录凭据信息
    /// </summary>
    public class UserLoginInfo
    {
        public string LoginProvider { get; set; } = string.Empty;
        public string ProviderKey { get; set; } = string.Empty;
        public string? ProviderDisplayName { get; set; }
    }
}
