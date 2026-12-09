namespace ACLPlugins.Abstractions.Time
{
    /// <summary>
    /// UTC 与系统本地时间互转。
    /// 约定：库里读出来的 Kind=Unspecified 按 UTC 处理；用户输入的 Kind=Unspecified 按系统本地时间处理。
    /// 返回的本地时间 Kind=Unspecified，返回的 UTC 时间 Kind=Utc。
    /// </summary>
    public interface ILocalClock
    {
        Task<TimeZoneInfo> GetLocalTimeZoneAsync();

        Task<DateTime> GetLocalNowAsync();

        Task<DateTime> ConvertToLocalAsync(DateTime utc);

        Task<DateTime> ConvertToUtcAsync(DateTime local);
    }

    /// <summary>已经拿到时区后的同步换算，给 Razor 渲染这类不方便 await 的地方用。</summary>
    public static class SiteTime
    {
        public static DateTime ToLocal(DateTime utc, TimeZoneInfo zone)
        {
            var u = utc.Kind switch
            {
                DateTimeKind.Utc => utc,
                DateTimeKind.Local => utc.ToUniversalTime(),
                _ => DateTime.SpecifyKind(utc, DateTimeKind.Utc)
            };
            return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(u, zone), DateTimeKind.Unspecified);
        }

        public static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
        {
            if (local.Kind == DateTimeKind.Utc) return local;
            if (local.Kind == DateTimeKind.Local) return local.ToUniversalTime();
            return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone);
        }

        /// <summary>系统时区的今天（00:00，Kind=Unspecified）。</summary>
        public static DateTime Today(TimeZoneInfo zone) => ToLocal(DateTime.UtcNow, zone).Date;

        public static string Format(DateTime? utc, TimeZoneInfo zone, string format = "yyyy-MM-dd HH:mm:ss", string empty = "—")
            => utc.HasValue ? ToLocal(utc.Value, zone).ToString(format) : empty;
    }
}
