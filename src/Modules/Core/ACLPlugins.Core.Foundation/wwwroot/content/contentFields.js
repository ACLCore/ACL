/**
 * 内容项表列 Code / Name 只对应模型自有部件上的同名字段。
 * 自有部件挂接名与内容类型名相同。与 ContentBuiltinFields 同一条规则。
 */
export function isBuiltinField(contentType, propertyName, field) {
  const name = String(propertyName || '');
  const type = String(contentType || '').trim();
  const leaf = String(field || '').trim();
  if (!type || !leaf) return false;
  const dot = name.indexOf('.');
  if (dot <= 0 || dot !== name.lastIndexOf('.')) return false;
  return name.slice(0, dot).toLowerCase() === type.toLowerCase()
    && name.slice(dot + 1).toLowerCase() === leaf.toLowerCase();
}

/** 列表列把 Part.Field 展成 Part__Field。 */
export function isBuiltinColumn(contentType, columnField, field) {
  const type = String(contentType || '').trim();
  const leaf = String(field || '').trim();
  if (!type || !leaf) return false;
  return String(columnField || '').toLowerCase() === (type + '__' + leaf).toLowerCase();
}
