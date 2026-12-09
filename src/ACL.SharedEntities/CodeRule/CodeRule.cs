using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Core.CodeRule;
using ACLPlugins.Core.Foundation.CodeRule.Services;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACL.SharedEntities
{
    [Table("Fnd_CodeRule")]
    [BusinessRules(typeof(CodeRuleRules))]
    public partial class CodeRule : BaseEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(50)]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        public partial string Name { get; set; }

        /// <summary>规则类别：内容字典 <c>CodeRuleCategory</c> 的内容项 Code。</summary>
        [ManagedProperty(DefaultValue = "Common")]
        [Required]
        [MaxLength(50)]
        [Display(Name = "规则类别")]
        public partial string Type { get; set; }

        [Computed]
        [Display(Name = "规则类别")]
        public string TypeName => _typeNameKey == Type ? _typeName ?? Type : Type;

        private string? _typeNameKey;
        private string? _typeName;

        public void LoadTypeName(string? name)
        {
            _typeNameKey = Type;
            _typeName = name;
        }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(200)]
        public partial string Description { get; set; }

        public partial List<CodeRuleDetail> Details { get; }
    }

    public static class CodeRuleRules
    {
        public static async Task OnSavingAsync(CodeRule entity, DataAction action, IServiceProvider sp)
        {
            entity.Code = entity.Code?.Trim() ?? "";
            entity.Name = entity.Name?.Trim() ?? "";
            entity.Description = entity.Description?.Trim() ?? "";
            entity.Type = entity.Type?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(entity.Code))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("规则编号不能为空。");
            if (string.IsNullOrWhiteSpace(entity.Name))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("规则名称不能为空。");
            if (string.IsNullOrWhiteSpace(entity.Type))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("规则类别不能为空。");

            var rules = sp.GetRequiredService<IRepository<CodeRule>>();

            if (action == DataAction.Update && entity.Id > 0)
            {
                var old = (await rules.GetListAsync(x => x.Id == entity.Id)).FirstOrDefault();
                if (old != null && !string.IsNullOrWhiteSpace(old.Code) && !string.Equals(old.Code, entity.Code, StringComparison.OrdinalIgnoreCase))
                    sp.GetService<CodeRuleService>()?.InvalidateCache(old.Code);
            }

            if (action is DataAction.Insert or DataAction.Copy or DataAction.Update)
            {
                var existing = (await rules.GetListAsync(x => x.Code == entity.Code)).FirstOrDefault(x => x.Id != entity.Id);
                if (existing != null)
                    throw ACLPlugins.Abstractions.Routing.DuplicateException.AlreadyExists("规则编号", entity.Code);
            }

            var catalog = sp.GetService<ICodeRuleAlgorithmCatalog>();
            var specMap = CodeRuleParamSpecLookup.Index(catalog?.GetAll() ?? Array.Empty<ICodeRuleAlgorithm>());

            var details = entity.Details;
            if (details == null) return;

            for (var i = 0; i < details.Count; i++)
            {
                var d = details[i];
                d.SortOrder = i + 1;
                if (string.IsNullOrWhiteSpace(d.AlgorithmClassName))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"第 {i + 1} 个编码段未选择算法。");
                d.PackParameters(CodeRuleParamSpecLookup.Resolve(specMap, d.AlgorithmClassName));
            }
        }
    }
}
