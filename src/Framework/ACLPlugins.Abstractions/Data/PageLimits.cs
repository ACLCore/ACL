using System;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 分页上限：所有对外分页入口共用，调用方传多大都不会原样下推到数据库。
    /// </summary>
    public static class PageLimits
    {
        /// <summary>单页最多行数。</summary>
        public const int MaxPageSize = 5000;

        /// <summary>页大小归一：非正数取 <paramref name="defaultSize"/>，再限制在 1..<see cref="MaxPageSize"/>。</summary>
        public static int ClampPageSize(int pageSize, int defaultSize) =>
            Math.Clamp(pageSize <= 0 ? defaultSize : pageSize, 1, MaxPageSize);

        /// <summary>页码从 1 开始。</summary>
        public static int ClampPageIndex(int pageIndex) => Math.Max(1, pageIndex);
    }
}
