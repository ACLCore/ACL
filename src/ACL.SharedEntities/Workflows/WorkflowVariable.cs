using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Workflows.Abstractions;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 工作流模块自己的变量目录。只给本模块流程读，不进系统参数。
    /// </summary>
    [Table("WF_VARIABLE")]
    public partial class WorkflowVariable : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(50)]
        [Display(Name = "变量名")]
        [NotDuplicate(ErrorMessage = "变量名不能重复")]
        public partial string Code { get; set; }

        [Display(Name = "数据类型")]
        public partial WorkflowVariableDataType DataType { get; set; }

        [MaxLength(500)]
        [Display(Name = "变量值")]
        [MatchesDataType]
        public partial string? Value { get; set; }

        [MaxLength(200)]
        [Display(Name = "描述")]
        public partial string? Description { get; set; }

        [System.AttributeUsage(System.AttributeTargets.Property)]
        private sealed class MatchesDataTypeAttribute : ValidationAttribute
        {
            protected override System.ComponentModel.DataAnnotations.ValidationResult? IsValid(
                object? value, System.ComponentModel.DataAnnotations.ValidationContext validationContext)
            {
                if (validationContext.ObjectInstance is not WorkflowVariable variable)
                    return System.ComponentModel.DataAnnotations.ValidationResult.Success;
                return WorkflowVariableDataTypes.TryParse(variable.DataType, variable.Value, out _, out var error)
                    ? System.ComponentModel.DataAnnotations.ValidationResult.Success
                    : new System.ComponentModel.DataAnnotations.ValidationResult(error);
            }
        }
    }
}
