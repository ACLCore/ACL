using System;
using System.Collections.Generic;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Transforms
{
    /// <summary>大小写转换。</summary>
    public sealed class CaseTransform : ICodeSegmentTransform
    {
        public string Key => "case";
        public string Name => "大小写";

        public IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => new[]
        {
            new CodeRuleParamSpec
            {
                Key = "mode",
                Label = "转换",
                Editor = "select",
                DefaultValue = "Upper",
                IsRequired = true,
                Options = new List<EnumOption>
                {
                    new() { Key = "Upper", RawValue = "Upper", Label = "转大写" },
                    new() { Key = "Lower", RawValue = "Lower", Label = "转小写" }
                }
            }
        };

        public string Apply(string value, CodeSegmentTransformContext context)
        {
            var mode = context.GetOptions<Options>().Mode;
            if (string.Equals(mode, "Lower", StringComparison.OrdinalIgnoreCase))
                return (value ?? "").ToLowerInvariant();
            return (value ?? "").ToUpperInvariant();
        }

        public sealed class Options
        {
            public string Mode { get; set; } = "Upper";
        }
    }
}
