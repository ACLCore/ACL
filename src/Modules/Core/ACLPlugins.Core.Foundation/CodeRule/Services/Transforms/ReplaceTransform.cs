using System;
using System.Collections.Generic;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Transforms
{
    /// <summary>查找替换；替换为空即删除（例如去掉横杠）。</summary>
    public sealed class ReplaceTransform : ICodeSegmentTransform
    {
        public string Key => "replace";
        public string Name => "替换";

        public IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => new[]
        {
            new CodeRuleParamSpec
            {
                Key = "find",
                Label = "查找",
                Editor = "text",
                Placeholder = "例如 -",
                IsRequired = true
            },
            new CodeRuleParamSpec
            {
                Key = "replaceWith",
                Label = "替换为",
                Editor = "text",
                Placeholder = "留空表示删除",
                DefaultValue = ""
            }
        };

        public string Apply(string value, CodeSegmentTransformContext context)
        {
            var opts = context.GetOptions<Options>();
            if (string.IsNullOrEmpty(opts.Find)) return value ?? "";
            return (value ?? "").Replace(opts.Find, opts.ReplaceWith ?? "", StringComparison.Ordinal);
        }

        public sealed class Options
        {
            public string Find { get; set; } = "";
            public string ReplaceWith { get; set; } = "";
        }
    }
}
