using ACLPlugins.Core.CodeRule;
using System.Collections.Generic;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms
{
    public class FixedTextAlgorithm : ICodeRuleAlgorithm
    {
        public string Name => "固定文本生成算法";
        public string Description => "输出固定的文本，例如 {\"Text\":\"P-\"}";
        public CodeRuleSegmentKind SegmentKind => CodeRuleSegmentKind.Constant;

        public IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => new[]
        {
            new CodeRuleParamSpec
            {
                Key = "Text",
                RowField = "paramValue",
                Label = "固定文本",
                Editor = "text",
                Placeholder = "例如 PO-、SO-"
            }
        };

        public string Generate(CodeRuleAlgorithmContext context)
        {
            if (context.ParsedOptions is FixedTextOptions ft)
                return ft.Text;
            if (context.ParsedOptions is string cachedText)
                return cachedText;

            return FixedTextOptions.Parse(context.Parameters).Text;
        }
    }
}
