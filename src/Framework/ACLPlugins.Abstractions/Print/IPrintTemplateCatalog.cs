namespace ACLPlugins.Abstractions.Print
{
    /// <summary>
    /// 供页面配置（PageConfig）等模块查询可用打印模板的轻量只读目录接口，避免跨模块直接耦合。
    /// </summary>
    public interface IPrintTemplateCatalog
    {
        Task<IReadOnlyList<PrintTemplateOption>> ListActiveAsync(
            string? category = null,
            CancellationToken ct = default);
    }

    public sealed record PrintTemplateOption(
        string Id,
        string Code,
        string Name,
        string Engine,
        string? Category = null);
}
