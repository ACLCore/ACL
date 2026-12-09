using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms
{
    /// <summary>
    /// ISO/IEC 7064 MOD 37,36 校验码：数字加字母的编码，校验字符也是 0-9 / A-Z 之一。
    /// 字母不区分大小写；分隔符（- / . 空格等）不参与计算，汉字等其他字符不支持。
    /// </summary>
    public class Iso7064Mod37_36CheckAlgorithm : CheckDigitAlgorithm
    {
        private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        private const int M = 36;

        public override string Name => "ISO 7064 校验码（含字母）";

        public override string Description => "数字加字母的编码末尾加一位校验字符（ISO/IEC 7064 MOD 37,36）。分隔符不参与计算。";

        public override bool TryCompute(string body, out char checkDigit)
        {
            checkDigit = '0';
            var p = M;
            var any = false;
            foreach (var raw in body ?? "")
            {
                var c = char.ToUpperInvariant(raw);
                var value = Alphabet.IndexOf(c);
                if (value < 0)
                {
                    if (IsSeparator(c)) continue;
                    return false;
                }

                any = true;
                var s = (p + value) % M;
                if (s == 0) s = M;
                p = s * 2 % (M + 1);
            }

            if (!any) return false;
            checkDigit = Alphabet[(M + 1 - p) % M];
            return true;
        }

        private static bool IsSeparator(char c) => c is '-' or '_' or '/' or '.' or ' ';
    }
}
