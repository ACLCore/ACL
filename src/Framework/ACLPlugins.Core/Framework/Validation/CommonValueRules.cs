using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Core.Framework.Validation
{
    public static class CommonValueRules
    {
        public const string PrecisionMessage = "小数位数必须在 0～6 之间。";
        public const string PeriodIntervalMessage = "周期间隔必须 ≥ 1。";

        public static void EnsurePrecision(int precision)
        {
            if (precision is < 0 or > 6) throw new InvalidRequestException(PrecisionMessage);
        }

        public static void EnsurePeriodInterval(int? interval)
        {
            if (interval is null or < 1) throw new InvalidRequestException(PeriodIntervalMessage);
        }
    }
}
