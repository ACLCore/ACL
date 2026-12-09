/** A partial child collection must never be submitted as a replacement. */
export async function loadCompleteCollection(fetchPage, { pageSize = 200, maxPages = 20 } = {}) {
  const rows = [];
  for (let page = 1; page <= maxPages; page++) {
    const result = await fetchPage(page, pageSize);
    if (!result?.ok || !Array.isArray(result.items)) throw new Error(result?.message || '子集合加载失败');
    if (result.items.length > pageSize) throw new Error('子集合分页响应超出请求范围');
    rows.push(...result.items);
    const total = Number.isInteger(result.total) && result.total >= 0 ? result.total : null;
    if (total !== null && rows.length > total) throw new Error('子集合总数与分页数据不一致');
    if (result.items.length < pageSize) {
      if (total !== null && rows.length !== total) throw new Error('子集合尚未完整加载');
      return rows;
    }
    if (total !== null && rows.length === total) return rows;
  }
  throw new Error('子集合超过加载上限，不能提交不完整的数据');
}
