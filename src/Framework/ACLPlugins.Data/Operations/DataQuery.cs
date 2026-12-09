namespace ACLPlugins.Data.Operations;

/// <summary>
/// 一次读取的全部条件。沿调用链传递，不存在实例上：页面钩子或规则里再查一次，不会改到外层这次读取的条件。
/// </summary>
internal sealed record DataQuery
{
    public string? ViewCode { get; init; }
    public string? Filter { get; init; }
    public string? OrderBy { get; init; }
    public string? Keyword { get; init; }
    public IReadOnlyList<string>? SearchFields { get; init; }
    public IReadOnlyList<string>? Includes { get; init; }

    /// <summary>为空取全部（导出全部、导出勾选走分批读取）。</summary>
    public (int Index, int Size)? Page { get; init; }

    /// <summary>不为空只取这些行（导出勾选）。</summary>
    public IReadOnlyCollection<object>? Ids { get; init; }

    /// <summary>不自动带出的视图 EagerLoad 属性（调用方没有这些关联的查看权限），返回前置空。</summary>
    public IReadOnlySet<string>? SkipEagerLoad { get; init; }

    /// <summary>当前用户无权查看的子表实体名；结果里所有层级、这些类型的子列表一律置为空集合。</summary>
    public IReadOnlySet<string>? DeniedChildEntities { get; init; }

    public static IReadOnlySet<string>? NameSet(IEnumerable<string>? names)
        => names == null ? null : new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
}
