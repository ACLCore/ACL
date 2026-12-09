using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms
{
    /// <summary>
    /// 从发号时传入的业务单据上读字段。截取、大小写等公共加工写在规则项的「加工」里，不绑在本算法上。
    /// </summary>
    public sealed class EntityFieldAlgorithm : ICodeRuleAlgorithm
    {
        public string Name => "业务字段";
        public string Description => "取发号单据上的字段。截取、大小写等请在段加工里配置。例如工单号、物料编码。";
        public CodeRuleSegmentKind SegmentKind => CodeRuleSegmentKind.Custom;

        public IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => new[]
        {
            new CodeRuleParamSpec
            {
                Key = "Field",
                Label = "字段",
                Editor = "text",
                Placeholder = "例如 MoCode、MitemCode、Line.Code",
                IsRequired = true
            }
        };

        public string Generate(CodeRuleAlgorithmContext context)
        {
            var opts = context.GetOptions<Options>();
            if (string.IsNullOrWhiteSpace(opts.Field))
                throw new InvalidRequestException($"编码规则【{context.RuleCode}】的业务字段段未配置字段名。");

            if (context.Entity == null)
            {
                if (context.IsPreview) return "??????";
                throw new InvalidRequestException(
                    $"编码规则【{context.RuleCode}】需要单据字段「{opts.Field}」，发号时未传入业务单据。");
            }

            if (!TryRead(context.Entity, opts.Field.Trim(), out var raw) || raw == null)
            {
                if (context.IsPreview) return "??????";
                throw new InvalidRequestException(
                    $"编码规则【{context.RuleCode}】在单据上找不到字段「{opts.Field}」。");
            }

            var text = Convert.ToString(raw)?.Trim() ?? "";
            if (string.IsNullOrEmpty(text))
            {
                if (context.IsPreview) return "??????";
                throw new InvalidRequestException(
                    $"编码规则【{context.RuleCode}】的字段「{opts.Field}」为空，无法生成编码。");
            }

            return text;
        }

        public static bool TryRead(object entity, string path, out object? value)
        {
            value = null;
            if (entity == null || string.IsNullOrWhiteSpace(path)) return false;

            object? current = entity;
            foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (current == null) return false;

                if (current is JsonElement jsonElem)
                {
                    if (jsonElem.ValueKind != JsonValueKind.Object) return false;
                    var found = false;
                    foreach (var prop in jsonElem.EnumerateObject())
                    {
                        if (string.Equals(prop.Name, segment, StringComparison.OrdinalIgnoreCase))
                        {
                            current = prop.Value.ValueKind switch
                            {
                                JsonValueKind.String => prop.Value.GetString(),
                                JsonValueKind.Number => prop.Value.GetRawText(),
                                JsonValueKind.True => true,
                                JsonValueKind.False => false,
                                JsonValueKind.Null => null,
                                _ => prop.Value
                            };
                            found = true;
                            break;
                        }
                    }
                    if (!found) return false;
                    continue;
                }

                if (current is IDictionary dict)
                {
                    var found = false;
                    foreach (var key in dict.Keys)
                    {
                        if (string.Equals(key?.ToString(), segment, StringComparison.OrdinalIgnoreCase))
                        {
                            current = dict[key];
                            found = true;
                            break;
                        }
                    }
                    if (!found) return false;
                    continue;
                }

                var propInfo = current.GetType().GetProperty(
                    segment,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
                if (propInfo == null || !propInfo.CanRead) return false;
                current = propInfo.GetValue(current);
            }

            value = current;
            return true;
        }

        public sealed class Options
        {
            public string Field { get; set; } = "";
        }
    }
}
