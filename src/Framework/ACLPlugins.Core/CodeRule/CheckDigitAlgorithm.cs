using System;
using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Core.CodeRule
{
    /// <summary>
    /// 校验码段：只能放在规则最后一段，按前面所有段的最终值算出一位校验字符。
    /// 子类只实现 <see cref="TryCompute"/>；生成与反向校验共用同一套计算。
    /// </summary>
    public abstract class CheckDigitAlgorithm : ICodeRuleAlgorithm
    {
        public abstract string Name { get; }
        public abstract string Description { get; }

        public CodeRuleAlgorithmRole Role => CodeRuleAlgorithmRole.Check;

        /// <summary>
        /// 计算 <paramref name="body"/> 的校验字符。含本算法不支持的字符时返回 false。
        /// </summary>
        public abstract bool TryCompute(string body, out char checkDigit);

        public string Generate(CodeRuleAlgorithmContext context)
        {
            var body = context?.AccumulatedResult ?? "";
            if (!TryCompute(body, out var checkDigit))
                throw new InvalidRequestException(
                    $"编码规则【{context?.RuleCode}】的编码「{body}」含有{Name}不支持的字符，请换用支持字母的校验算法。");
            return checkDigit.ToString();
        }

        /// <summary>完整编码（含末位校验字符）是否通过校验。</summary>
        public bool Verify(string? code)
        {
            code = code?.Trim();
            if (string.IsNullOrEmpty(code) || code.Length < 2) return false;
            return TryCompute(code[..^1], out var expected)
                && char.ToUpperInvariant(code[^1]) == expected;
        }
    }
}
