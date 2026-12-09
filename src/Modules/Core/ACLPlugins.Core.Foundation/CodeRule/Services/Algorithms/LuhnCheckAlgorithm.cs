using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms
{
    /// <summary>
    /// Luhn（ISO/IEC 7812 模 10）校验码，银行卡号使用的算法。只适用于纯数字编码。
    /// </summary>
    public class LuhnCheckAlgorithm : CheckDigitAlgorithm
    {
        public override string Name => "Luhn 校验码";

        public override string Description => "纯数字编码末尾加一位校验数字（银行卡号同款）。能发现任意一位录错和绝大多数相邻两位颠倒。";

        public override bool TryCompute(string body, out char checkDigit)
        {
            checkDigit = '0';
            if (string.IsNullOrEmpty(body)) return false;

            var sum = 0;
            var doubleDigit = true;
            for (var i = body.Length - 1; i >= 0; i--)
            {
                var c = body[i];
                if (c is < '0' or > '9') return false;
                var digit = c - '0';
                if (doubleDigit)
                {
                    digit *= 2;
                    if (digit > 9) digit -= 9;
                }
                sum += digit;
                doubleDigit = !doubleDigit;
            }

            checkDigit = (char)('0' + (10 - sum % 10) % 10);
            return true;
        }
    }
}
