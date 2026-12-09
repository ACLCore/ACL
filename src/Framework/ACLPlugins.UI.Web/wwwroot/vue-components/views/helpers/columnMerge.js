/** 按 VXE 实际显示顺序合并，排序/筛选后的索引不能使用源数据 rowIndex。 */
function sameRawScalar(left, right) {
  return left === right || (Number.isNaN(left) && Number.isNaN(right));
}

export function createColumnSpanMethod(columns, getValue) {
  const fields = new Set(columns.filter(col => col.mergeCells === true).map(col => col.propertyName));
  if (!fields.size) return null;
  return ({ row, column, visibleData, data, $rowIndex }) => {
    const field = column.field;
    if (!fields.has(field)) return { rowspan: 1, colspan: 1 };
    const rows = visibleData || data || [];
    const index = rows[$rowIndex] === row ? $rowIndex : rows.indexOf(row);
    const value = getValue(row, field);
    // 只比较原始标量值，避免格式化文本相同但实际值不同的记录被合并。
    if (index < 0 || value == null || value === '' || typeof value === 'object') {
      return { rowspan: 1, colspan: 1 };
    }
    if (index > 0 && sameRawScalar(getValue(rows[index - 1], field), value)) {
      return { rowspan: 0, colspan: 0 };
    }
    let end = index + 1;
    while (end < rows.length && sameRawScalar(getValue(rows[end], field), value)) end++;
    return { rowspan: end - index, colspan: 1 };
  };
}
