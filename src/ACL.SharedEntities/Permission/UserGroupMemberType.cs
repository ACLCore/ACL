using System.ComponentModel.DataAnnotations;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 用户组组员类型。组长由管理员在用户组里指定，身份本身不额外授予权限码。
    /// 组员和组长拿到的权限都来自用户组挂上的角色。
    /// </summary>
    public enum UserGroupMemberType
    {
        [Display(Name = "组员")]
        Member = 0,

        [Display(Name = "组长")]
        Owner = 1
    }
}
