namespace ACLPlugins.Content
{
    /// <summary>虚拟表的一页查询。Take 最大 200。</summary>
    public sealed class ContentListQuery
    {
        public int Skip { get; init; }
        public int Take { get; init; } = 25;
        public string? Code { get; init; }
        public string? OrgId { get; init; }
        public string? EnterpriseId { get; init; }
        public string? Sort { get; init; }
        public bool Descending { get; init; }
        public string? FilterField { get; init; }
        public string? FilterValue { get; init; }

        /// <summary>列头筛选。字段是 code、name，或可筛选字段的编码。同一字段多个值是或，多个字段是与。</summary>
        public IReadOnlyList<ContentColumnFilter>? Filters { get; init; }

        /// <summary>是否要总数。要：页取完后单独数一次，数到 <see cref="MaxCountedTotal"/> 为止；不要：Total 为 -1，只取这一页。</summary>
        public bool IncludeTotal { get; init; } = true;

        /// <summary>总数最多数到这里：再多一条就停，返回这个数并标记 <see cref="ContentItemPage.TotalCapped"/>。</summary>
        public const int MaxCountedTotal = 10_000;

        public int NormalizedTake => Take <= 0 ? 25 : Math.Min(Take, MaxTake);
        public const int MaxTake = 200;
        public int NormalizedSkip => Skip < 0 ? 0 : Skip;

        /// <summary>一列筛选最多多少个取值：每个取值是一个 SQL 参数，几千个会撞库的参数上限、拖垮执行计划。</summary>
        public const int MaxFilterValues = 500;

        /// <summary>
        /// 最多多少个不同的筛选列（同字段重复出现按合并后算一列，字段名不区分大小写）：每列是一个 IN 子查询，
        /// 列太多时 SQL Server 生成不了执行计划（参数没超也会失败）。超了在入口拒绝，不截断。
        /// </summary>
        public const int MaxFilterColumns = 32;

        /// <summary>最深翻到第几行：OFFSET 越深越慢，更深的数据应该靠筛选/排序定位，不是翻页。</summary>
        public const int MaxSkip = 500_000;

        /// <summary>入口校验：超出上限抛 <see cref="ArgumentException"/>（接口层映射为参数错误），不把查询发给数据库。</summary>
        public void Validate()
        {
            if (Skip > MaxSkip)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"Skip 不能超过 {MaxSkip}（实际 {Skip}）；请用筛选或排序缩小范围。");
            if (Filters == null) return;
            var columns = Filters.Where(f => f != null)
                .Select(f => (f.Field ?? "").Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
            if (columns > MaxFilterColumns)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"筛选列不能超过 {MaxFilterColumns} 个（合并同字段后实际 {columns} 个）。");
            // 多列叠加的总量不在这里按取值数估算：按实际生成的 SQL 参数数在拼 SQL 处校验（ContentIndexQuery.MaxParametersPerStatement）
            foreach (var filter in Filters)
            {
                var count = filter?.Values?.Count ?? 0;
                if (count > MaxFilterValues)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"列 [{filter!.Field}] 的筛选取值不能超过 {MaxFilterValues} 个（实际 {count}）。");
            }
        }
    }

    public sealed class ContentColumnFilter
    {
        public string Field { get; init; } = "";
        public IReadOnlyList<string> Values { get; init; } = Array.Empty<string>();
    }

    public sealed class ContentItemPage
    {
        public int Total { get; init; }

        /// <summary>命中超过 <see cref="ContentListQuery.MaxCountedTotal"/> 时为 true，<see cref="Total"/> 只是下限。</summary>
        public bool TotalCapped { get; init; }

        public IReadOnlyList<ContentItem> Items { get; init; } = Array.Empty<ContentItem>();
    }
}
