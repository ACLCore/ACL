using System;

namespace ACLPlugins.Core.Users.Pages.Profile
{
    public sealed class ProfileEditModel
    {
        public string? UserName { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Description { get; set; }
    }

    public sealed class UserSignatureConfig
    {
        public string SignatureData { get; set; } = string.Empty;
        public bool EnableSignature { get; set; }
        public bool HasSignPassword { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public sealed class UserOrgViewItem
    {
        public string OrgCode { get; set; } = string.Empty;
        public string OrgName { get; set; } = string.Empty;
        public bool IsDefault { get; set; }
        public bool IsOrgAdmin { get; set; }
        public string ScopeSummary { get; set; } = string.Empty;
    }

    public sealed class UserRoleViewItem
    {
        public string RoleCode { get; set; } = string.Empty;
        public string RoleName { get; set; } = string.Empty;
        public string OrgSummary { get; set; } = string.Empty;
        public string SourceText { get; set; } = string.Empty;
    }

    public sealed class UserGroupViewItem
    {
        public long GroupId { get; set; }
        public string GroupCode { get; set; } = string.Empty;
        public string GroupName { get; set; } = string.Empty;
        public string OrgName { get; set; } = string.Empty;
        public bool IsOwner { get; set; }
    }
}
