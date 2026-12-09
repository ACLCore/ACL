namespace ACLPlugins.Abstractions.Time
{
    /// <summary>
    /// 当前时间的唯一来源。只给 UTC，库里一律存 UTC。
    /// 业务代码不要直接用 DateTime.Now，要本地时间走 <see cref="ILocalClock"/>。
    /// </summary>
    public interface IClock
    {
        DateTime UtcNow { get; }
    }
}
