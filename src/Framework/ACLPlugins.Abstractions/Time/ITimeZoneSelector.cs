namespace ACLPlugins.Abstractions.Time
{
    /// <summary>
    /// 决定页面显示用哪个时区。
    /// 目前只有一层：系统设置里的默认时区，缺省 Asia/Shanghai。以后按用户设置时区时，在这里扩展。
    /// </summary>
    public interface ITimeZoneSelector
    {
        ValueTask<TimeZoneInfo> GetTimeZoneAsync();
    }
}
