using System.Collections.Generic;

namespace ACLPlugins.Data
{
    public class PagedResult<T>
    {
        public int Total { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public List<T> Items { get; set; } = new List<T>();

        /// <summary>只数到上限就停了：<see cref="Total"/> 是下限，界面显示「Total+」。</summary>
        public bool TotalCapped { get; set; }

        /// <summary>本次候选是否覆盖该组织的全部节点。未设置时不出现在 JSON 里。</summary>
        public bool? CoversAll { get; set; }

        public PagedResult() { }

        public PagedResult(int total, List<T> items)
        {
            Total = total;
            Items = items;
        }

        public PagedResult(int total, List<T> items, int pageIndex, int pageSize)
        {
            Total = total;
            Items = items;
            PageIndex = pageIndex;
            PageSize = pageSize;
        }
    }
}
