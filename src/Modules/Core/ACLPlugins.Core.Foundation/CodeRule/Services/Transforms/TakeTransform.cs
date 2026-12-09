using System;
using System.Collections.Generic;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Transforms
{
    /// <summary>从头/从尾截取固定长度。</summary>
    public sealed class TakeTransform : ICodeSegmentTransform
    {
        public string Key => "take";
        public string Name => "截取";

        public IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => new[]
        {
            new CodeRuleParamSpec
            {
                Key = "from",
                Label = "方向",
                Editor = "select",
                DefaultValue = "Tail",
                IsRequired = true,
                Options = new List<EnumOption>
                {
                    new() { Key = "Head", RawValue = "Head", Label = "从头截取" },
                    new() { Key = "Tail", RawValue = "Tail", Label = "从尾截取" }
                }
            },
            new CodeRuleParamSpec
            {
                Key = "length",
                Label = "长度",
                Editor = "number",
                DefaultValue = "2",
                Min = 1,
                Max = 100,
                IsRequired = true
            }
        };

        public string Apply(string value, CodeSegmentTransformContext context)
        {
            var opts = context.GetOptions<Options>();
            return Slice(value ?? "", opts.From, opts.Length);
        }

        public static string Slice(string text, string from, int length)
        {
            if (string.IsNullOrEmpty(text) || length <= 0) return text;
            if (text.Length <= length) return text;
            if (string.Equals(from, "Tail", StringComparison.OrdinalIgnoreCase))
                return text[^length..];
            return text[..length];
        }

        public sealed class Options
        {
            public string From { get; set; } = "Tail";
            public int Length { get; set; } = 2;
        }
    }
}
