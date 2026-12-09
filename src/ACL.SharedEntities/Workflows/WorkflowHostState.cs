using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 工作流模块宿主级键值状态表（历史迁移标记等）。
    /// </summary>
    [Table("WF_HOST_STATE")]
    [HardDelete]
    public partial class WorkflowHostState : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "状态键")]
        [NotDuplicate(ErrorMessage = "状态键不能重复")]
        public partial string Key { get; set; }

        [MaxLength(500)]
        [Display(Name = "状态值")]
        public partial string? Value { get; set; }
    }
}