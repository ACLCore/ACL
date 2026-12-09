using System;
using System.Threading.Tasks;

namespace ACLPlugins.Abstractions.Time
{
    /// <summary>语义化日期时间格式常量，避免魔法字符串分散在各层。</summary>
    public static class SiteTimeFormats
    {
        public const string Default = "yyyy-MM-dd HH:mm:ss";
        public const string DateOnly = "date";
        public const string TimeOnly = "time";
    }

    public sealed record SiteTimeOptions(TimeZoneInfo Zone, string DateFormat)
    {
        public static SiteTimeOptions Default { get; } = new(TimeZoneInfo.Utc, SiteTimeFormats.Default);
        public bool Is12Hour => DateFormat.Contains("hh", StringComparison.Ordinal);
    }

    /// <summary>全站统一的站点时区与日期时间格式化入口（Blazor 页面、Host、Excel 导出共用）。</summary>
    public interface ISiteTimeFormatter
    {
        ValueTask<SiteTimeOptions> GetOptionsAsync();
        string Format(DateTime? value, SiteTimeOptions options, string? editorType = null, string? format = null, string empty = "—");
        string FormatRelative(DateTime value, SiteTimeOptions options, bool includeYesterdayTime = false);
    }
}
