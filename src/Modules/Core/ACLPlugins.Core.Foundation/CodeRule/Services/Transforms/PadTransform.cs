using System;
using System.Collections.Generic;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Transforms
{
    /// <summary>左/右补位到固定长度。</summary>
    public sealed class PadTransform : ICodeSegmentTransform
    {
        public string Key => "pad";
        public string Name => "补位";

        public IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => new[]
        {
            new CodeRuleParamSpec
            {
                Key = "side",
                Label = "方向",
                Editor = "select",
                DefaultValue = "Left",
                IsRequired = true,
                Options = new List<EnumOption>
                {
                    new() { Key = "Left", RawValue = "Left", Label = "左侧补" },
                    new() { Key = "Right", RawValue = "Right", Label = "右侧补" }
                }
            },
            new CodeRuleParamSpec
            {
                Key = "length",
                Label = "目标长度",
                Editor = "number",
                DefaultValue = "4",
                Min = 1,
                Max = 64,
                IsRequired = true
            },
            new CodeRuleParamSpec
            {
                Key = "padChar",
                Label = "补位字符",
                Editor = "text",
                DefaultValue = "0",
                Placeholder = "单个字符，默认 0",
                IsRequired = true
            }
        };

        public string Apply(string value, CodeSegmentTransformContext context)
        {
            var opts = context.GetOptions<Options>();
            var text = value ?? "";
            if (opts.Length <= 0 || text.Length >= opts.Length) return text;

            var ch = string.IsNullOrEmpty(opts.PadChar) ? '0' : opts.PadChar[0];
            if (string.Equals(opts.Side, "Right", StringComparison.OrdinalIgnoreCase))
                return text.PadRight(opts.Length, ch);
            return text.PadLeft(opts.Length, ch);
        }

        public sealed class Options
        {
            public string Side { get; set; } = "Left";
            public int Length { get; set; } = 4;
            public string PadChar { get; set; } = "0";
        }
    }
}
