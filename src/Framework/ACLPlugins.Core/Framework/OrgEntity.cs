using System.ComponentModel.DataAnnotations;
using ACLPlugins.Data;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 需要按组织隔离的实体基类。继承它即声明该表有 <see cref="OrgId"/> 与 <see cref="EnterpriseId"/>。
    /// </summary>
    public abstract partial class OrgEntity : BaseEntity, IHasOrg
    {
        [ManagedProperty(DefaultValue = IHasOrg.Global)]
        [Required]
        [MaxLength(IHasOrg.MaxLength)]
        [Display(Name = "组织")]
        // virtual：子类 override 后 [NotDuplicate] 的声明类就是子类，
        // 组织内唯一键能把 OrgId 与业务列合成同一个联合索引（蓝图 A10）。
        public virtual partial string OrgId { get; set; }

        [ManagedProperty(DefaultValue = IHasOrg.Global)]
        [Required]
        [MaxLength(IHasOrg.MaxLength)]
        [Display(Name = "企业")]
        public partial string EnterpriseId { get; set; }
    }
}
