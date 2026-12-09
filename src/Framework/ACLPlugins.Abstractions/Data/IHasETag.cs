namespace ACLPlugins.Data
{
    /// <summary>
    /// 统一接口：具备乐观锁并发控制标签 (ETag / Version) 的实体
    /// </summary>
    public interface IHasETag
    {
        /// <summary>
        /// 实体并发控制标签（数值字符串，从 "1" 开始，每次更新自动 +1）
        /// </summary>
        string ETag { get; set; }
    }
}
