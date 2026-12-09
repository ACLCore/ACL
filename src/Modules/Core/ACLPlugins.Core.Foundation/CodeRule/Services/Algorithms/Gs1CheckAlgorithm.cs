using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms
{
    /// <summary>
    /// GS1 模 10 校验码：GTIN（EAN-13 / UPC）、SSCC、GLN 等 GS1 标识的末位。
    /// 从右往左权重 3、1 交替。只适用于纯数字编码。
    /// </summary>
    public class Gs1CheckAlgorithm : CheckDigitAlgorithm
    {
        public override string Name => "GS1 校验码";

        public override string Description => "GS1 标准末位校验数字，用于 EAN-13 商品码、SSCC 箱码等。只适用于纯数字编码。";

        public override bool TryCompute(string body, out char checkDigit)
        {
            checkDigit = '0';
            if (string.IsNullOrEmpty(body)) return false;

            var sum = 0;
            var weight = 3;
            for (var i = body.Length - 1; i >= 0; i--)
            {
                var c = body[i];
                if (c is < '0' or > '9') return false;
                sum += (c - '0') * weight;
                weight = 4 - weight;
            }

            checkDigit = (char)('0' + (10 - sum % 10) % 10);
            return true;
        }
    }
}
