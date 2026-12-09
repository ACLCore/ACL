namespace ACLPlugins.Data
{
    /// <summary>
    /// 仓储读到的数据取决于谁在读（会话组织/企业、系统会话）。按读者缓存查询结果时，
    /// 缓存键必须带上 <see cref="ReadScopeKey"/>，否则 A 组织读到的结果会被 B 组织从缓存拿到（主线评审 #3）。
    /// </summary>
    public interface IReadScopeSource
    {
        /// <summary>当前读者的范围标识：系统会话（不过滤）为空串；匿名为 #anonymous；否则“组织|企业”。</summary>
        string ReadScopeKey { get; }

        /// <summary>用户会话的组织；系统会话为 null（调用方可以按参数指定组织）。匿名为空串（什么组织都不是）。</summary>
        string? ReaderOrgId { get; }
    }
}
