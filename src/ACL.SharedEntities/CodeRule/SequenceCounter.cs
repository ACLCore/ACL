using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.CodeRule;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 流水号计数器，按 (RuleCode, ResetKey) 唯一隔离计数桶（永不重置用 <see cref="SequenceResetKey.Never"/>，禁止空串）。
    /// 不含 OrgId 列，组织隔离通过配置不同规则实现。
    /// </summary>
    [Table("FND_SEQ_COUNTER")]
    [HardDelete]
    public partial class SequenceCounter : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "规则编码")]
        [NotDuplicate(Group = "Unique", ErrorMessage = "(规则编码 + 重置键) 不能重复")]
        public partial string RuleCode { get; set; }

        [ManagedProperty(DefaultValue = SequenceResetKey.Never)]
        [Required]
        [MaxLength(100)]
        [Display(Name = "重置键")]
        [NotDuplicate(Group = "Unique")]
        public partial string ResetKey { get; set; }

        [Display(Name = "当前值")]
        public partial int CurrentValue { get; set; }
    }
}
