using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace ACLPlugins.UI.Definition.ClientMetaModel
{
    /// <summary>
    /// 将 ColumnDefinitions 规范为前端 CSS <c>grid-template-columns</c> 值。
    /// 约定直接使用 CSS（如 <c>1fr</c>、<c>160px</c>）；对 <c>*</c>、<c>Auto</c>、纯数字等别名做兼容转换。
    /// </summary>
    public static class GridColumnDefinitionNormalizer
    {
        private static readonly Regex StarPattern = new(@"^(\d+(\.\d+)?)\*$", RegexOptions.Compiled);

        /// <summary>
        /// 将一列或多列宽声明转为空格分隔的 CSS grid-template-columns。
        /// </summary>
        public static string ToCssGridTemplate(params string[] columns)
        {
            if (columns == null || columns.Length == 0)
                return string.Empty;

            return string.Join(" ", columns
                .SelectMany(SplitTokens)
                .Select(NormalizeToken)
                .Where(t => !string.IsNullOrWhiteSpace(t)));
        }

        /// <summary>规范化已拼接的模板字符串（防御：外部直接赋 Meta.ColumnDefinitions）。</summary>
        public static string NormalizeTemplate(string? template)
        {
            if (string.IsNullOrWhiteSpace(template))
                return string.Empty;
            return ToCssGridTemplate(template);
        }

        private static string[] SplitTokens(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return Array.Empty<string>();
            return raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        }

        public static string NormalizeToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return string.Empty;

            var t = token.Trim();

            // 别名兼容：* / 2* → fr
            if (t == "*")
                return "1fr";
            var star = StarPattern.Match(t);
            if (star.Success)
                return star.Groups[1].Value + "fr";

            // 别名兼容：Auto → auto
            if (t.Equals("Auto", StringComparison.OrdinalIgnoreCase))
                return "auto";

            // 纯数字 → px
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                return t + "px";

            // 已是 CSS：1fr / 160px / minmax(...) / % 等，原样保留
            return t;
        }
    }
}
