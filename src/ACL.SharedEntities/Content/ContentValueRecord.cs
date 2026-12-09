using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 可筛选字段的值索引（YesSql 的 Map Index）：一行一个值，按 (ItemId, FieldId, Ordinal) 唯一。
    /// 由内容管理器在保存内容行的同一事务里整行重写，不是业务实体：没有审计列、ETag、软删除，
    /// 内容行删除时一起物理删除（见 acl-plugin-entity-definition 的硬删除例外）。
    /// 组织/企业冗余自内容行，查询能先按 (ContentType, OrgId, EnterpriseId, FieldId, 值) 走索引。
    /// </summary>
    [Table("SYS_CONTENT_VALUE")]
    [HardDelete]
    public class ContentValueRecord
    {
        /// <summary>文本索引最多存的 UTF-8 字节数；超出部分只在 DataJson 里。</summary>
        public const int TextMaxBytes = 1200;

        [Key]
        [Display(Name = "主键")]
        public long Id { get; set; }

        [Required]
        [Display(Name = "内容行")]
        public long ItemId { get; set; }

        [Required]
        [MaxLength(100)]
        [Display(Name = "模型")]
        public string ContentType { get; set; } = "";

        [Required]
        [MaxLength(IHasOrg.MaxLength)]
        [Display(Name = "组织")]
        public string OrgId { get; set; } = IHasOrg.Global;

        [Required]
        [MaxLength(IHasOrg.MaxLength)]
        [Display(Name = "企业")]
        public string EnterpriseId { get; set; } = IHasOrg.Global;

        /// <summary>SYS_CONTENT_FIELD.Id。字段改名不影响索引行；字段定义保存时保留原 Id。</summary>
        [Required]
        [Display(Name = "字段")]
        public long FieldId { get; set; }

        /// <summary>同一字段多个值（多选引用）时的序号，从 0 开始。</summary>
        [Required]
        [Display(Name = "序号")]
        public int Ordinal { get; set; }

        /// <summary>小写、截到 <see cref="TextMaxBytes"/> 字节（不切开字符）。按二进制排序比较，各库一致。</summary>
        [MaxLength(TextMaxBytes)]
        [Display(Name = "文本")]
        public string? TextValue { get; set; }

        [Column(TypeName = "decimal(28,8)")]
        [Display(Name = "数值")]
        public decimal? NumberValue { get; set; }

        [Display(Name = "布尔")]
        public bool? Flag { get; set; }

        [Display(Name = "时间")]
        public DateTime? At { get; set; }
    }
}
