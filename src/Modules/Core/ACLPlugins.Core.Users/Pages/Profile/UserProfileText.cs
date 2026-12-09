using System;
using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Data;

namespace ACLPlugins.Core.Users.Pages.Profile
{
    /// <summary>
    /// 个人中心给人看的文案。组织星号、账号级超级管理员和签名开关都不直接露到卡片上。
    /// </summary>
    public static class UserProfileText
    {
        public const string AllOrganizations = "全部组织";
        public const string NoOrganization = "未分配组织";

        public static string OrgName(string? code, IReadOnlyDictionary<string, string>? names)
        {
            if (string.IsNullOrWhiteSpace(code) || IHasOrg.IsGlobal(code))
                return AllOrganizations;

            if (names != null && names.TryGetValue(code, out var name) && !string.IsNullOrWhiteSpace(name))
                return name;

            return code;
        }

        /// <summary>
        /// 当前组织：具体会话组织优先，其次默认所属组织，全局会话写成「全部组织」。
        /// </summary>
        public static string CurrentOrganization(
            string? sessionOrg,
            IReadOnlyList<UserOrgViewItem> memberships,
            IReadOnlyDictionary<string, string>? names)
        {
            if (!string.IsNullOrWhiteSpace(sessionOrg) && !IHasOrg.IsGlobal(sessionOrg))
                return OrgName(sessionOrg, names);

            var home = memberships.FirstOrDefault(item => item.IsDefault) ?? memberships.FirstOrDefault();
            if (home != null && !IHasOrg.IsGlobal(home.OrgCode) && !string.IsNullOrWhiteSpace(home.OrgName))
                return home.OrgName;

            if (IHasOrg.IsGlobal(sessionOrg))
                return AllOrganizations;

            return NoOrganization;
        }

        public static string RoleEmpty(bool isSuperAdmin) =>
            isSuperAdmin
                ? "超级管理员按账号生效，这里只列出另外分配的角色"
                : "暂未分配角色";

        public static bool SignatureIsActive(UserSignatureConfig signature) =>
            signature.EnableSignature
            && (!string.IsNullOrWhiteSpace(signature.SignatureData) || signature.HasSignPassword);

        public static string SignatureStatus(UserSignatureConfig signature) =>
            SignatureIsActive(signature) ? "已启用电子签名二次认证" : "未开启电子签名校验";

        public static string SignatureAction(UserSignatureConfig signature) =>
            string.IsNullOrWhiteSpace(signature.SignatureData) ? "采集" : "重绘";
    }
}
