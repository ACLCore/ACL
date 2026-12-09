using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 计量单位主数据。
    /// </summary>
    [Table("Fnd_MeasureUnit")]
    [BusinessRules(typeof(MeasureUnitRules))]
    public partial class MeasureUnit : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(50)]
        [Display(Name = "单位编码")]
        [NotDuplicate(ErrorMessage = "单位编码不能重复")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "单位名称")]
        public partial string Name { get; set; }

        [MaxLength(20)]
        [Display(Name = "符号")]
        public partial string? Symbol { get; set; }

        [ManagedProperty(DefaultValue = MeasureUnitCategory.Quantity)]
        [Required]
        [Display(Name = "类别")]
        public partial MeasureUnitCategory Category { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "小数位数")]
        public partial int Precision { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [MaxLength(500)]
        [Display(Name = "备注")]
        public partial string? Remark { get; set; }
    }

    public static class MeasureUnitRules
    {
        public static async Task OnSavingAsync(MeasureUnit entity, DataAction action, IServiceProvider sp)
        {
            if (entity.Code != null)
                entity.Code = entity.Code.Trim();
            if (entity.Name != null)
                entity.Name = entity.Name.Trim();
            if (entity.Symbol != null)
                entity.Symbol = entity.Symbol.Trim();

            CommonValueRules.EnsurePrecision(entity.Precision);

            if (action == DataAction.Update && entity.Id > 0)
            {
                var existing = await sp.GetRequiredService<IRepository<MeasureUnit>>().FindAsync(entity.Id);
                if (existing != null && !string.Equals(existing.Code, entity.Code, StringComparison.Ordinal))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("单位编码已保存，不能修改。请停用后新增一个单位。");
            }
        }
    }
}
