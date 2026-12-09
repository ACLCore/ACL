namespace ACLPlugins.Content
{
    /// <summary>
    /// 从内容行的 JSON 重建值索引（SYS_CONTENT_VALUE）。结果与逐条保存写出的索引一致；
    /// 按批差异写，重复执行无副作用，中途失败后再跑一次就从未完成的批次接着修好。
    /// </summary>
    public interface IContentIndexRebuilder
    {
        /// <param name="contentType">只重建这一类型；null 重建全部类型。</param>
        /// <param name="batchSize">每批内容行数，每批一个事务。</param>
        Task RebuildAsync(string? contentType, int batchSize, CancellationToken cancellationToken = default);
    }
}
