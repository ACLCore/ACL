namespace ACLPlugins.Abstractions.Time
{
    /// <summary>
    /// 系统/用户时区下拉的选项来源。
    /// Key 为 IANA / 系统时区 Id，Value 为展示文案（含 UTC 偏移）。
    /// </summary>
    public interface ITimeZoneSelectListProvider
    {
        IReadOnlyList<KeyValuePair<string, string>> GetTimeZoneSelectList();
    }
}
