using System.ComponentModel.DataAnnotations;
using ACLPlugins.Data;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// "全局 + 本组织"实体的基类（内容项、页面配置）。<see cref="OrgId"/> / <see cref="EnterpriseId"/> 为 <c>*</c>（<see cref="IHasOrg.Global"/>）即全局；两列都不允许为空。
    /// </summary>
    public abstract partial class SharedOrgEntity : BaseEntity, IHasSharedOrg
    {
        [ManagedProperty(DefaultValue = IHasOrg.Global)]
        [Required]
        [MaxLength(IHasOrg.MaxLength)]
        [Display(Name = "组织")]
        // virtual：子类 override 后可以把组织并进自己的 [NotDuplicate] 联合唯一键。
        public virtual partial string OrgId { get; set; }

        [ManagedProperty(DefaultValue = IHasOrg.Global)]
        [Required]
        [MaxLength(IHasOrg.MaxLength)]
        [Display(Name = "企业")]
        public virtual partial string EnterpriseId { get; set; }
    }
}
