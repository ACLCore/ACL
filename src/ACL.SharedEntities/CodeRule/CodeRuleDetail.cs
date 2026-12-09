using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Threading.Tasks;
using ACLPlugins.Core.CodeRule;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 编码规则明细
    /// </summary>
    [Table("Fnd_CodeRuleDetail")]
    [BusinessRules(typeof(CodeRuleDetailRules))]
    public partial class CodeRuleDetail : BaseEntity
    {
        [ParentId]
        [Required]
        public partial long CodeRuleId { get; set; }

        public partial int SortOrder { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(200)]
        public partial string AlgorithmClassName { get; set; }

        /// <summary>当前算法 <see cref="ICodeRuleAlgorithm.GetParameterSpecs"/>，不落库，查询时挂上供界面按实现渲染。</summary>
        public List<CodeRuleParamSpec>? ParamSpecs { get; set; }

        /// <summary>算法显示名，不落库。Lookup 回显用，避免框里露出完整类名。</summary>
        [NotMapped]
        public string? AlgorithmName { get; set; }

        /// <summary>算法段形态；不落库，选算法时回填。与 <see cref="AlgorithmRole"/> 一起决定参数弹窗是否显示「加工」。</summary>
        [NotMapped]
        public CodeRuleSegmentKind SegmentKind { get; set; } = CodeRuleSegmentKind.Custom;

        /// <summary>算法用途；不落库，选算法时回填。校验段不显示「加工」。</summary>
        [NotMapped]
        public CodeRuleAlgorithmRole AlgorithmRole { get; set; } = CodeRuleAlgorithmRole.Segment;

        [ManagedProperty(DefaultValue = "")]
        public partial string Parameters { get; set; }

        /// <summary>
        /// 本段公共加工步骤 JSON 数组，如 [{"key":"take","from":"Tail","length":2},{"key":"case","mode":"Upper"}]。
        /// 算法产出原值后由引擎依次执行；界面在参数弹窗的「加工」区编辑。
        /// </summary>
        [ManagedProperty(DefaultValue = "")]
        [MaxLength(2000)]
        public partial string Transforms { get; set; }

        /// <summary>当前 Shell 可用的段加工目录，不落库，查询时挂上供参数弹窗选用。</summary>
        public List<CodeSegmentTransformInfo>? AvailableTransforms { get; set; }

        public partial int? Length { get; set; }

        /// <summary>界面「取值 / 格式」：常量文本、日期格式或流水重置周期。不落库，由 Parameters JSON 编解码。</summary>
        [ManagedProperty(DefaultValue = "")]
        [NotMapped]
        [Display(Name = "取值 / 格式")]
        public string ParamValue
        {
            get => GetProperty(ParamValueProperty);
            set => SetProperty(ParamValueProperty, value ?? "");
        }

        /// <summary>流水起始值。不落库，编入 Parameters JSON。</summary>
        [NotMapped]
        [Display(Name = "起始值")]
        public partial int? StartValue { get; set; }

        /// <summary>流水步长。不落库，编入 Parameters JSON。</summary>
        [NotMapped]
        [Display(Name = "步长")]
        public partial int? Step { get; set; }

        /// <summary>
        /// 从 <see cref="Parameters"/> 回填界面字段。查询挂上 <see cref="ParamSpecs"/> 后调用一次。
        /// </summary>
        public void HydrateUiFromParameters()
        {
            if (ParamSpecs is not { Count: > 0 }) return;
            if (!TryReadObject(Parameters, out var root)) return;

            foreach (var spec in ParamSpecs)
            {
                if (string.IsNullOrWhiteSpace(spec.Key) || string.IsNullOrWhiteSpace(spec.RowField))
                    continue;

                var field = spec.RowField;
                if (field.Equals("paramValue", StringComparison.OrdinalIgnoreCase))
                    SetProperty(ParamValueProperty, ReadString(root, spec.Key));
                else if (field.Equals("startValue", StringComparison.OrdinalIgnoreCase))
                    SetProperty(StartValueProperty, ReadInt(root, spec.Key));
                else if (field.Equals("step", StringComparison.OrdinalIgnoreCase))
                    SetProperty(StepProperty, ReadInt(root, spec.Key));
                else if (field.Equals("length", StringComparison.OrdinalIgnoreCase)
                    && ReadInt(root, spec.Key) is int length)
                    Length = length;
            }
        }

        /// <summary>
        /// 按算法 specs 把界面字段写入 <see cref="Parameters"/>。无规格则不动已有 JSON。
        /// </summary>
        public void PackParameters(IReadOnlyList<CodeRuleParamSpec>? specs = null)
        {
            var list = specs ?? ParamSpecs;
            if (list is not { Count: > 0 })
                return;

            var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var spec in list)
            {
                if (string.IsNullOrWhiteSpace(spec.Key)) continue;
                var value = ReadUiValue(spec);
                dict[spec.Key] = value;
                if (string.Equals(spec.RowField, "length", StringComparison.OrdinalIgnoreCase)
                    && value is int length)
                    Length = length;
            }
            Parameters = JsonSerializer.Serialize(dict);
        }

        private object? ReadUiValue(CodeRuleParamSpec spec)
        {
            var field = spec.RowField ?? "";
            object? raw;
            if (string.IsNullOrWhiteSpace(field))
            {
                raw = TryReadObject(Parameters, out var stored) ? ReadRaw(stored, spec.Key) : null;
            }
            else if (field.Equals("paramValue", StringComparison.OrdinalIgnoreCase))
            {
                raw = GetProperty(ParamValueProperty);
            }
            else if (field.Equals("startValue", StringComparison.OrdinalIgnoreCase))
            {
                raw = GetProperty(StartValueProperty);
            }
            else if (field.Equals("step", StringComparison.OrdinalIgnoreCase))
            {
                raw = GetProperty(StepProperty);
            }
            else if (field.Equals("length", StringComparison.OrdinalIgnoreCase))
            {
                raw = Length;
            }
            else
            {
                raw = null;
            }

            var editor = spec.Editor ?? "text";
            if (editor.Equals("number", StringComparison.OrdinalIgnoreCase))
            {
                if (raw is int i) return i;
                if (raw is long l) return (int)l;
                if (int.TryParse(raw?.ToString(), out var n)) return n;
                return 0;
            }

            return raw?.ToString() ?? "";
        }

        private static int? ReadInt(JsonElement root, string key)
        {
            if (!root.TryGetProperty(key, out var prop)) return null;
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var n)) return n;
            if (prop.ValueKind == JsonValueKind.String && int.TryParse(prop.GetString(), out var parsed)) return parsed;
            return null;
        }

        private static object? ReadRaw(JsonElement root, string key)
        {
            if (!root.TryGetProperty(key, out var prop) || prop.ValueKind == JsonValueKind.Null)
                return null;
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var n)) return n;
            if (prop.ValueKind == JsonValueKind.String) return prop.GetString();
            if (prop.ValueKind == JsonValueKind.True) return true;
            if (prop.ValueKind == JsonValueKind.False) return false;
            return prop.ToString();
        }

        private static string ReadString(JsonElement root, string key)
        {
            if (!root.TryGetProperty(key, out var prop) || prop.ValueKind == JsonValueKind.Null)
                return "";
            return prop.ValueKind == JsonValueKind.String ? (prop.GetString() ?? "") : prop.ToString();
        }

        private static bool TryReadObject(string? json, out JsonElement root)
        {
            root = default;
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
                root = doc.RootElement.Clone();
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }

    public static class CodeRuleDetailRules
    {
        public static Task OnSavingAsync(CodeRuleDetail entity, DataAction action, IServiceProvider sp)
        {
            var catalog = sp.GetService<ICodeRuleAlgorithmCatalog>();
            var algorithms = catalog?.GetAll() ?? Array.Empty<ICodeRuleAlgorithm>();
            var index = entity.SortOrder > 0 ? entity.SortOrder - 1 : 0;
            if (catalog != null && action is (DataAction.Insert or DataAction.Copy or DataAction.Update))
                RequireAlgorithm(algorithms, entity, index);
            if (action is (DataAction.Insert or DataAction.Copy or DataAction.Update))
            {
                var transforms = sp.GetService<ICodeSegmentTransformCatalog>()?.GetAll()
                    ?? Array.Empty<ICodeSegmentTransform>();
                CodeSegmentTransforms.Validate(entity.Transforms, transforms, index);
            }
            var specs = CodeRuleParamSpecLookup.Resolve(
                CodeRuleParamSpecLookup.Index(algorithms),
                entity.AlgorithmClassName);
            entity.PackParameters(specs);
            return Task.CompletedTask;
        }

        public static ICodeRuleAlgorithm RequireAlgorithm(IEnumerable<ICodeRuleAlgorithm> algorithms, CodeRuleDetail detail, int index)
            => CodeRuleAlgorithms.Find(algorithms, detail.AlgorithmClassName)
                ?? throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(
                    $"第 {index + 1} 个编码段的算法「{detail.AlgorithmClassName}」不存在，可能所在模块未加载或已改名，请重新选择。");
    }
}
