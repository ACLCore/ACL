export function selectedCollectionRows(existing, result, selection) {
  const field = selection.matchField;
  const read = (row, name) => row[name] ?? row[name[0].toUpperCase() + name.slice(1)];
  const plan = reconcileSelectionCollection(existing, result.keys, result.items, {
    complete: true, childKey: row => read(row, field), itemKey: item => item.key,
    create: item => {
      if (!result.valueField) throw new Error('数据源未声明返回值字段');
      const value = read(item.data, result.valueField[0].toLowerCase() + result.valueField.slice(1));
      if (value == null || String(value) !== item.key) throw new Error('子集合匹配值与数据源不一致');
      return {[field]: value};
    }
  });
  const byKey = new Map([...plan.retained, ...plan.added].map(row => [String(read(row, field)), row]));
  return result.keys.map(key => byKey.get(String(key)));
}

/** Returns a plan only. The host editor owns applying it and undoing it. */
export function reconcileSelectionCollection(existing, selectedKeys, resolvedItems, { childKey, itemKey, create, complete }) {
  if (complete !== true) throw new Error('The complete existing collection is required.');
  const old = new Map();
  for (const child of existing) {
    const key = String(childKey(child));
    if (old.has(key)) throw new Error('Duplicate child match key.');
    old.set(key, child);
  }
  const selected = new Set(selectedKeys.map(String));
  const resolved = new Map();
  for (const item of resolvedItems) {
    const key = String(itemKey(item));
    if (resolved.has(key)) throw new Error('Duplicate source match key.');
    resolved.set(key, item);
  }
  const retained = [], added = [], removed = [];
  for (const key of selected) {
    if (old.has(key)) retained.push(old.get(key));
    else {
      if (!resolved.has(key)) throw new Error('Cannot create a child from an unresolved selection.');
      added.push(create(resolved.get(key)));
    }
  }
  for (const [key, child] of old) if (!selected.has(key)) removed.push(child);
  return { retained, added, removed };
}
