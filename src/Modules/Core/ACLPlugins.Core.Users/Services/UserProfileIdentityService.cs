using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Users.Pages.Profile;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>
    /// 个人中心当前登录用户的查询与基本资料修改。
    /// </summary>
    public static class UserProfileIdentityService
    {
        /// <summary>
        /// 按当前登录会话里的 UserCode 或用户 ID 查人，不能用可能重名的显示姓名去查。
        /// </summary>
        public static async Task<SysUser?> ResolveAuthenticatedUserAsync(ISqlSugarClient db, ICurrentUserService? currentUser)
        {
            if (db == null || currentUser == null) return null;

            var rawUserId = currentUser.UserId?.Trim();
            if (string.IsNullOrEmpty(rawUserId))
                return null;

            var isNumericId = long.TryParse(rawUserId, out var parsedUid) && parsedUid > 0;
            return await db.Queryable<SysUser>()
                .Where(u => !u.IsDeleted && (u.UserCode == rawUserId || (isNumericId && u.Id == parsedUid)))
                .FirstAsync();
        }

        public static async Task<bool> UpdateOwnProfileAsync(
            ISqlSugarClient db,
            ICurrentUserService? currentUser,
            ProfileEditModel model)
        {
            if (db == null || model == null || string.IsNullOrWhiteSpace(model.UserName))
                return false;

            var user = await ResolveAuthenticatedUserAsync(db, currentUser);
            if (user == null)
                return false;

            var trimmedName = model.UserName.Trim();
            var trimmedPhone = model.Phone?.Trim();
            var trimmedEmail = model.Email?.Trim();
            var trimmedDesc = model.Description?.Trim();

            var rows = await db.Updateable<SysUser>()
                .SetColumns(u => new SysUser
                {
                    UserName = trimmedName,
                    Phone = trimmedPhone,
                    Email = trimmedEmail,
                    Description = trimmedDesc
                })
                .Where(u => u.Id == user.Id && !u.IsDeleted)
                .ExecuteCommandAsync();

            return rows > 0;
        }
    }
}
