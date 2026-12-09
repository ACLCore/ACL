using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Json;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;

namespace ACL.SharedEntities.PageConfig
{
    /// <summary>
    /// 页面业务控制配置实体（PageConfig）
    /// 存放单据与页面级的开关配置、编码规则关联及打印模板等业务参数。
    /// 纯净领域实体，零 ORM 依赖。
    /// </summary>
    [Table("ACL_PAGE_CONFIG")]
    [BusinessRules(typeof(PageConfigRules))]
    public partial class PageConfig : SharedOrgEntity
    {
        /// <summary>
        /// 雪花主键ID（显式标注字符串序列化转换器，确保跨端传输防止精度溢出）
        /// </summary>
        [Key]
        [Display(Name = "主键ID")]
        [JsonConverter(typeof(LongToStringConverter))]
        public override long Id
        {
            get => base.Id;
            set => base.Id = value;
        }

        /// <summary>
        /// 工厂组织；空为全局通用默认配置，非空为该组织专属配置。组织隔离见 <see cref="SharedOrgEntity"/>。
        /// </summary>
        [Display(Name = "工厂组织ID")]
        [NotDuplicate(Group = "OrgPageConfigKey")]
        public override string OrgId { get => base.OrgId; set => base.OrgId = value; }

        [NotDuplicate(Group = "OrgPageConfigKey")]
        public override string EnterpriseId { get => base.EnterpriseId; set => base.EnterpriseId = value; }

        /// <summary>
        /// 单据/页面唯一标识（如 wms.shipping_order 或 ShippingOrder）
        /// </summary>
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "页面标识")]
        [NotDuplicate(Group = "OrgPageConfigKey")]
        public partial string PageCode { get; set; }

        /// <summary>
        /// 配置项唯一键（如 EnableDeliveryControl, NumberRule）
        /// </summary>
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "配置项键")]
        [NotDuplicate(Group = "OrgPageConfigKey", ErrorMessage = "同一组织下该页面的配置项键不能重复")]
        public partial string ConfigKey { get; set; }

        /// <summary>
        /// 配置项显示名称（如 先上架后发货控制, 单号生成规则）
        /// </summary>
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(200)]
        [Display(Name = "配置项名称")]
        public partial string ConfigName { get; set; }

        /// <summary>
        /// 配置类型（Enable / NumberRule / PrintTemplate / Custom）
        /// </summary>
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(50)]
        [Display(Name = "配置类型")]
        public partial string ConfigType { get; set; }

        /// <summary>
        /// 配置实际生效值（字符串、标量或精简JSON）
        /// </summary>
        [MaxLength(2000)]
        [Display(Name = "配置实际值")]
        public partial string? ConfigValue { get; set; }

        /// <summary>
        /// 业务说明与操作指引
        /// </summary>
        [MaxLength(500)]
        [Display(Name = "业务说明")]
        public partial string? Description { get; set; }

        /// <summary>
        /// 是否启用（true: 启用, false: 停用）
        /// </summary>
        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsActive { get; set; }

        /// <summary>汇总页展示用，不入库。由列表投影写入。</summary>
        [NotMapped]
        public string? DefaultValueText { get; set; }

        [Computed]
        [Display(Name = "默认值")]
        public string DefaultValue => DefaultValueText ?? string.Empty;
    }

    /// <summary>通用保存不能改页面配置。值只由业务页的页面配置命令写入。</summary>
    public static class PageConfigRules
    {
        public static Task OnSavingAsync(PageConfig entity, DataAction action, IServiceProvider sp)
        {
            ReadOnlyTable.GuardSystemMaintained(action, "页面配置由各业务页面维护");
            return Task.CompletedTask;
        }
    }
}