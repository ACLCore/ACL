using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ACLPlugins.Abstractions.Time;
using ACLPlugins.Content;
using ACLPlugins.Content.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ACLPlugins.Core.Time
{
    /// <summary>系统时区设置节，全局作用域。没保存过时用 Asia/Shanghai。</summary>
    public sealed class SiteTimeSettings : ContentPart
    {
        [Display(Name = "默认时区", Description = "显示与编辑日期时间的默认时区（IANA，如 Asia/Shanghai）；有夏令时会自动应用")]
        public string TimeZone { get; set; } = SiteTimeParams.DefaultTimeZoneId;
    }

    public static class SiteTimeParams
    {
        public const string DefaultTimeZoneId = "Asia/Shanghai";

        /// <summary>按时区名找 TimeZoneInfo；空或认不出时退回 Asia/Shanghai。</summary>
        public static TimeZoneInfo Resolve(string? id)
        {
            if (!string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id.Trim(), out var zone))
                return zone;
            return TimeZoneInfo.TryFindSystemTimeZoneById(DefaultTimeZoneId, out var sh)
                ? sh
                : TimeZoneInfo.CreateCustomTimeZone(DefaultTimeZoneId, TimeSpan.FromHours(8), DefaultTimeZoneId, DefaultTimeZoneId);
        }

        /// <summary>转换为浏览器 Intl.DateTimeFormat 可识别的 IANA 时区 ID。</summary>
        public static string ToIanaId(string? id)
        {
            var zone = Resolve(id);
            if (zone.HasIanaId) return zone.Id;
            return TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : DefaultTimeZoneId;
        }
    }

    public sealed class SystemClock : IClock
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }

    /// <summary>
    /// 列出系统可用时区，标签为 <c>(UTC±HH:mm) ZoneId</c>，先按偏移再按 Id 排序。
    /// 基于 <see cref="TimeZoneInfo"/>；夏令时由系统时区数据自动处理。
    /// </summary>
    public sealed class DefaultTimeZoneSelectListProvider : ITimeZoneSelectListProvider
    {
        private readonly object _gate = new();
        private IReadOnlyList<KeyValuePair<string, string>>? _items;

        public IReadOnlyList<KeyValuePair<string, string>> GetTimeZoneSelectList()
        {
            if (_items != null) return _items;
            lock (_gate)
            {
                _items ??= TimeZoneInfo.GetSystemTimeZones()
                    .OrderBy(z => z.BaseUtcOffset)
                    .ThenBy(z => z.Id, StringComparer.Ordinal)
                    .Select(z => new KeyValuePair<string, string>(z.Id, FormatLabel(z)))
                    .ToList();
            }
            return _items;
        }

        /// <summary>展示标签：<c>(UTC+08:00) Asia/Shanghai</c>。</summary>
        public static string FormatLabel(TimeZoneInfo zone)
        {
            var offset = zone.GetUtcOffset(DateTime.UtcNow);
            var sign = offset < TimeSpan.Zero ? "-" : "+";
            var abs = offset.Duration();
            return $"(UTC{sign}{abs:hh\\:mm}) {zone.Id}";
        }
    }

    /// <summary>
    /// 从系统设置 <see cref="SiteTimeSettings"/> 读系统时区。
    /// 不另做缓存，系统设置自己有；读失败时用默认值。
    /// </summary>
    public sealed class SiteTimeZoneSelector : ITimeZoneSelector
    {
        private readonly ISiteSettingsService _settings;

        public SiteTimeZoneSelector(ISiteSettingsService settings) => _settings = settings;

        public async ValueTask<TimeZoneInfo> GetTimeZoneAsync()
        {
            try
            {
                return SiteTimeParams.Resolve((await _settings.GetAsync<SiteTimeSettings>()).TimeZone);
            }
            catch
            {
                return SiteTimeParams.Resolve(null);
            }
        }
    }

    /// <summary>同一作用域（请求、页面会话）内只解析一次时区。</summary>
    public sealed class LocalClock : ILocalClock
    {
        private readonly IClock _clock;
        private readonly ITimeZoneSelector _selector;
        private TimeZoneInfo? _zone;

        public LocalClock(IClock clock, ITimeZoneSelector selector)
        {
            _clock = clock;
            _selector = selector;
        }

        public async Task<TimeZoneInfo> GetLocalTimeZoneAsync() => _zone ??= await _selector.GetTimeZoneAsync();

        public async Task<DateTime> GetLocalNowAsync() => SiteTime.ToLocal(_clock.UtcNow, await GetLocalTimeZoneAsync());

        public async Task<DateTime> ConvertToLocalAsync(DateTime utc) => SiteTime.ToLocal(utc, await GetLocalTimeZoneAsync());

        public async Task<DateTime> ConvertToUtcAsync(DateTime local) => SiteTime.ToUtc(local, await GetLocalTimeZoneAsync());
    }

    public sealed class SiteTimeFormatter : ISiteTimeFormatter
    {
        private static readonly Regex TimeSuffixRegex =
            new(@"\s*[Hh]+:mm(?::ss)?(?:\s*tt)?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly ITimeZoneSelector _zoneSelector;
        private readonly ISiteSettingsService _settings;

        public SiteTimeFormatter(ITimeZoneSelector zoneSelector, ISiteSettingsService settings)
        {
            _zoneSelector = zoneSelector;
            _settings = settings;
        }

        public async ValueTask<SiteTimeOptions> GetOptionsAsync()
        {
            var zone = await _zoneSelector.GetTimeZoneAsync();
            var dateFormat = SiteTimeFormats.Default;
            try
            {
                var general = await _settings.GetSectionAsync("GeneralSiteSettings");
                var fmt = general?["DateFormat"]?.ToString() ?? general?["dateFormat"]?.ToString();
                if (!string.IsNullOrWhiteSpace(fmt))
                    dateFormat = fmt.Trim();
            }
            catch
            {
                // 设置未就绪时回退默认格式
            }
            return new SiteTimeOptions(zone, dateFormat);
        }

        public string Format(DateTime? value, SiteTimeOptions options, string? editorType = null, string? format = null, string empty = "—")
        {
            if (!value.HasValue || value.Value == default) return empty;
            var raw = value.Value;
            var isPureDateOrTime = string.Equals(editorType, "Date", StringComparison.OrdinalIgnoreCase)
                || string.Equals(editorType, "Time", StringComparison.OrdinalIgnoreCase);
            var display = isPureDateOrTime ? raw : SiteTime.ToLocal(raw, options.Zone);

            var globalFmt = string.IsNullOrWhiteSpace(options.DateFormat) ? SiteTimeFormats.Default : options.DateFormat.Trim();
            var colFmt = format?.Trim();
            var culture = CultureInfo.CurrentUICulture;

            if (string.Equals(colFmt, SiteTimeFormats.DateOnly, StringComparison.OrdinalIgnoreCase)
                || string.Equals(colFmt, "dateonly", StringComparison.OrdinalIgnoreCase)
                || string.Equals(editorType, "Date", StringComparison.OrdinalIgnoreCase))
            {
                return display.ToString(StripTime(globalFmt), culture);
            }

            if (string.Equals(colFmt, SiteTimeFormats.TimeOnly, StringComparison.OrdinalIgnoreCase)
                || string.Equals(colFmt, "timeonly", StringComparison.OrdinalIgnoreCase))
            {
                return display.ToString(options.Is12Hour ? "hh:mm:ss tt" : "HH:mm:ss", culture);
            }

            if (string.Equals(editorType, "Time", StringComparison.OrdinalIgnoreCase))
                return display.ToString(options.Is12Hour ? "hh:mm tt" : "HH:mm", culture);

            if (!string.IsNullOrWhiteSpace(colFmt))
                return display.ToString(colFmt, culture);

            return display.ToString(globalFmt, culture);
        }

        public string FormatRelative(DateTime value, SiteTimeOptions options, bool includeYesterdayTime = false)
        {
            var local = SiteTime.ToLocal(value, options.Zone);
            var today = SiteTime.Today(options.Zone);
            var timeFmt = options.Is12Hour ? "hh:mm tt" : "HH:mm";
            var culture = CultureInfo.CurrentUICulture;
            if (local.Date == today)
                return local.ToString(timeFmt, culture);
            if (local.Date == today.AddDays(-1))
                return includeYesterdayTime ? "昨天 " + local.ToString(timeFmt, culture) : "昨天";
            if (local.Year == today.Year)
                return local.ToString("MM-dd", culture);
            return local.ToString(StripTime(options.DateFormat), culture);
        }

        public static string StripTime(string? format)
        {
            if (string.IsNullOrWhiteSpace(format)) return "yyyy-MM-dd";
            var stripped = TimeSuffixRegex.Replace(format.Trim(), string.Empty).Trim();
            return string.IsNullOrEmpty(stripped) ? "yyyy-MM-dd" : stripped;
        }
    }

    public static class SiteTimeServiceCollectionExtensions
    {
        public static IServiceCollection AddSiteTimeZone(this IServiceCollection services)
        {
            services.TryAddSingleton<IClock, SystemClock>();
            services.TryAddSingleton<ITimeZoneSelectListProvider, DefaultTimeZoneSelectListProvider>();
            services.AddScoped<ITimeZoneSelector, SiteTimeZoneSelector>();
            services.AddScoped<ILocalClock, LocalClock>();
            services.AddScoped<ISiteTimeFormatter, SiteTimeFormatter>();
            return services;
        }
    }

    /// <summary>
    /// 列表查询条件里的时间是用户按本地时间填的（如 LoginTime ge 2026-09-27 00:00:00），
    /// 字段在库里存 UTC 时，要先把这些时间换成 UTC 再查。
    /// </summary>
    public static class LocalTimeFilter
    {
        public static string? ToUtc(string? filter, IEnumerable<string> utcFields, TimeZoneInfo zone)
        {
            if (string.IsNullOrWhiteSpace(filter)) return filter;
            var names = utcFields.Where(n => !string.IsNullOrWhiteSpace(n)).Select(Regex.Escape).ToList();
            if (names.Count == 0) return filter;

            var pattern = $@"\b(?<f>{string.Join("|", names)})\s+(?<op>eq|neq|gt|ge|lt|le)\s+(?<q>'?)(?<v>\d{{4}}-\d{{2}}-\d{{2}}(?:[ T]\d{{2}}:\d{{2}}(?::\d{{2}})?)?)\k<q>";
            return Regex.Replace(filter, pattern, m =>
            {
                var raw = m.Groups["v"].Value.Replace('T', ' ');
                string[] formats = { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd" };
                if (!DateTime.TryParseExact(raw, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
                    return m.Value;
                var utc = SiteTime.ToUtc(local, zone);
                var q = m.Groups["q"].Value;
                return $"{m.Groups["f"].Value} {m.Groups["op"].Value} {q}{utc:yyyy-MM-dd HH:mm:ss}{q}";
            }, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
    }
}
