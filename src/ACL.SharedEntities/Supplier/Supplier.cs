using System.Text.Json.Serialization;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACL.SharedEntities
{
    /// <summary>供应商类型。</summary>
    public enum SupplierType
    {
        制造商 = 1,
        分销商 = 2,
        服务商 = 3,
        其他 = 99
    }

    /// <summary>供应商状态。</summary>
    public enum SupplierStatus
    {
        启用 = 1,
        停用 = 0
    }

    /// <summary>
    /// 供应商主数据。全企业共用，不按组织隔离。
    /// </summary>
    [Table("CSM_SUPPLIER")]
    [BusinessRules(typeof(SupplierRules))]
    public partial class Supplier : BaseEntity
    {
        [Required]
        [Display(Name = "供应商编码")]
        [MaxLength(40)]
        [NotDuplicate(ErrorMessage = "供应商编码不能重复")]
        public partial string Code { get; set; }

        [Required]
        [Display(Name = "供应商名称")]
        [MaxLength(240)]
        [NotDuplicate(Group = "TypeName")]
        public partial string Name { get; set; }

        [MaxLength(100)]
        [Display(Name = "简称")]
        public partial string? ShortName { get; set; }

        [MaxLength(200)]
        [Display(Name = "英文名称")]
        [OtherTypeRequiresEnglishName]
        public partial string? EnglishName { get; set; }

        [MaxLength(4000)]
        [Display(Name = "描述")]
        public partial string? Description { get; set; }

        [Display(Name = "供应商类型")]
        [NotDuplicate(Group = "TypeName", ErrorMessage = "同一类型的供应商名称不能重复")]
        public partial SupplierType? Type { get; set; }

        [ManagedProperty(DefaultValue = SupplierStatus.启用)]
        [Display(Name = "状态")]
        public partial SupplierStatus Status { get; set; }

        [MaxLength(100)]
        [Display(Name = "所在区域")]
        public partial string? Region { get; set; }

        [MaxLength(40)]
        [Display(Name = "税号")]
        [RegularExpression(@"^[A-Z0-9]{15,20}$", ErrorMessage = "税号格式不正确（须为15-20位大写字母+数字）")]
        public partial string? TaxNumber { get; set; }

        [MaxLength(80)]
        [Display(Name = "联系人")]
        public partial string? Contacts { get; set; }

        [MaxLength(40)]
        [Display(Name = "联系电话")]
        public partial string? ContactNumber { get; set; }

        [MaxLength(400)]
        [Display(Name = "联系地址")]
        public partial string? ContactAddress { get; set; }

        [MaxLength(100)]
        [Display(Name = "电子邮箱")]
        public partial string? Email { get; set; }

        [MaxLength(20)]
        [Display(Name = "邮编")]
        public partial string? ZipCode { get; set; }

        [MaxLength(50)]
        [Display(Name = "ERP编码")]
        public partial string? ErpCode { get; set; }

        [MaxLength(2000)]
        [Display(Name = "备注")]
        public partial string? Remark { get; set; }

        [JsonIgnore]
        public partial List<SupplierAddress> AddressList { get; }

        [JsonIgnore]
        public partial List<SupplierMaterial> MaterialList { get; }

        [AttributeUsage(AttributeTargets.Property)]
        private sealed class OtherTypeRequiresEnglishNameAttribute : ValidationAttribute
        {
            protected override System.ComponentModel.DataAnnotations.ValidationResult? IsValid(
                object? value, System.ComponentModel.DataAnnotations.ValidationContext validationContext)
            {
                if (validationContext.ObjectInstance is not Supplier supplier)
                    return System.ComponentModel.DataAnnotations.ValidationResult.Success;
                if (supplier.Type == SupplierType.其他 && string.IsNullOrWhiteSpace(supplier.EnglishName))
                    return new System.ComponentModel.DataAnnotations.ValidationResult("当供应商类型为其他时，英文名称不能为空");
                return System.ComponentModel.DataAnnotations.ValidationResult.Success;
            }
        }
    }

    public static class SupplierRules
    {
        public static async Task OnSavingAsync(Supplier entity, DataAction action, IServiceProvider sp)
        {
            if (action == DataAction.Delete)
            {
                var materials = sp.GetRequiredService<IRepository<SupplierMaterial>>();
                var count = await materials.GetCountAsync(m => m.SupplierId == entity.Id);
                if (count > 0)
                    throw new ACLPlugins.Abstractions.Routing.ConflictException($"供应商【{entity.Name}】已维护物料，禁止删除！");
            }
        }
    }
}
