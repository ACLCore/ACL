import { normalizeMeta } from './normalizeMeta.js';

export function resolveTreeConfig(rawSource, keyField = 'id') {
  if (!rawSource) return null;
  const source = typeof rawSource === 'object' ? normalizeMeta(rawSource) : {};
  const showLine = (source.showLine ?? source.line) !== false;
  const indent = source.indent ?? 16;
  const rest = { ...source };
  delete rest.line;
  delete rest.rootParentValue;
  delete rest.indent;
  delete rest.showLine;
  return Object.assign({
    childrenField: 'children',
    rowField: keyField || 'id',
    parentField: 'parentId',
    transform: false,
    expandAll: false,
    showLine,
    indent,
    accordion: false,
    reserve: true
  }, rest, { showLine, indent });
}

export function resolveTreeParentKey(item, parentField) {
  if (!item || !parentField) return parentField || 'parentId';
  if (Object.prototype.hasOwnProperty.call(item, parentField)) return parentField;
  const camel = parentField.charAt(0).toLowerCase() + parentField.slice(1);
  const pascal = parentField.charAt(0).toUpperCase() + parentField.slice(1);
  if (Object.prototype.hasOwnProperty.call(item, camel)) return camel;
  if (Object.prototype.hasOwnProperty.call(item, pascal)) return pascal;
  return parentField;
}

export function normalizeTransformRootParents(data, rawConfig) {
  const cfg = rawConfig && typeof rawConfig === 'object' ? normalizeMeta(rawConfig) : null;
  const list = data || [];
  if (!cfg || !cfg.transform) return;
  const parentField = cfg.parentField || 'parentId';
  const rootVal = String(cfg.rootParentValue ?? '0');
  for (const item of list) {
    if (!item || typeof item !== 'object') continue;
    const key = resolveTreeParentKey(item, parentField);
    const pVal = item[key];
    if (pVal !== null && pVal !== undefined && String(pVal) === rootVal) {
      item[key] = null;
    }
  }
}

/**
 * Pure tree-table drag-and-drop reorder & reparent logic.
 * Preserves 64-bit snowflake IDs as strings and only marks rows whose parentId or sortOrder
 * actually changed (never marking unchanged subtrees dirty on level recalculation).
 */
export function applyTreeRowDrop({
  rows = [],
  tableData = [],
  dragRow = null,
  newRow = null,
  dragPos = null,
  dragToChild = false,
  treeConfig = {},
  markDirty = () => {}
}) {
  const cfg = treeConfig || {};
  const pField = cfg.parentField || 'parentId';
  const childrenField = cfg.childrenField || 'children';
  const rootRaw = cfg.rootParentValue ?? cfg.RootParentValue ?? '0';
  const rowId = (row) => (row == null ? null : (row.id ?? row.Id));
  const rowParent = (row) => (row == null ? null : (row.parentId ?? row.ParentId ?? row[pField]));
  const toParentId = (v) => {
    if (v == null || v === '' || String(v) === 'null') return String(rootRaw);
    return String(v);
  };

  const setParent = (row, parentId) => {
    const next = toParentId(parentId);
    const prev = toParentId(rowParent(row));
    row.parentId = next;
    row.ParentId = next;
    row[pField] = next;
    if (prev !== next) markDirty(row);
  };

  const setOrder = (row, order) => {
    if ((row.sortOrder ?? row.SortOrder) === order) return;
    row.sortOrder = order;
    row.SortOrder = order;
    markDirty(row);
  };

  const setLevel = (row, level) => {
    if ((row.level ?? row.Level) === level) return;
    row.level = level;
    row.Level = level;
  };

  const toChild = !!(dragToChild || dragPos === 'inner');
  const resolveDropParentId = () => {
    if (!dragRow || !newRow || dragRow === newRow) return rowParent(dragRow);
    return toChild ? rowId(newRow) : rowParent(newRow);
  };

  const relevelFlat = (list) => {
    const byId = new Map();
    list.forEach((row) => {
      const id = rowId(row);
      if (id != null) byId.set(String(id), row);
    });
    const levelCache = new Map();
    const calcLevel = (row) => {
      const id = String(rowId(row) ?? '');
      if (levelCache.has(id)) return levelCache.get(id);
      const pid = toParentId(rowParent(row));
      let level = 1;
      if (pid !== String(rootRaw) && byId.has(pid)) level = calcLevel(byId.get(pid)) + 1;
      levelCache.set(id, level);
      return level;
    };
    list.forEach((row) => { if (row) setLevel(row, calcLevel(row)); });
  };

  let reloadTree = false;
  const hasNested = rows.some(r => Array.isArray(r?.[childrenField] || r?.children) && (r[childrenField] || r.children).length);
  if (hasNested) {
    const walk = (nodes, parentId, parentLevel) => {
      (nodes || []).forEach((node, i) => {
        if (!node) return;
        setParent(node, parentId);
        setOrder(node, i + 1);
        const level = parentLevel + 1;
        setLevel(node, level);
        const kids = node[childrenField] || node.children;
        if (Array.isArray(kids) && kids.length) walk(kids, rowId(node), level);
      });
    };
    walk(rows, rootRaw, 0);
    if (toChild && dragRow && newRow && dragRow !== newRow
      && toParentId(rowParent(dragRow)) !== toParentId(rowId(newRow))) {
      setParent(dragRow, rowId(newRow));
      markDirty(dragRow);
      if (newRow.isLeaf != null || newRow.IsLeaf != null) {
        newRow.isLeaf = false;
        newRow.IsLeaf = false;
      }
      relevelFlat(tableData);
      reloadTree = true;
    }
  } else {
    if (dragRow) {
      setParent(dragRow, resolveDropParentId());
      markDirty(dragRow);
      if (toChild && newRow && (newRow.isLeaf != null || newRow.IsLeaf != null)) {
        newRow.isLeaf = false;
        newRow.IsLeaf = false;
      }
    }
    const byParent = new Map();
    rows.forEach((row) => {
      if (!row) return;
      const pid = toParentId(rowParent(row));
      if (!byParent.has(pid)) byParent.set(pid, []);
      byParent.get(pid).push(row);
    });
    byParent.forEach((siblings) => {
      siblings.forEach((row, i) => setOrder(row, i + 1));
    });
    relevelFlat(rows);
    if (toChild) reloadTree = true;
  }

  const flat = [];
  const collect = (nodes) => {
    (nodes || []).forEach((n) => {
      if (!n) return;
      flat.push(n);
      const kids = n[childrenField] || n.children;
      if (Array.isArray(kids) && kids.length) collect(kids);
    });
  };
  if (hasNested) collect(rows);
  else flat.push(...rows);

  const shown = new Set(flat);
  const hidden = tableData.filter(r => !shown.has(r));
  hidden.forEach(r => {
    if (!tableData.includes(r)) tableData.push(r);
  });

  if (reloadTree) {
    tableData.forEach((r) => {
      if (!r) return;
      if (Object.prototype.hasOwnProperty.call(r, 'children')) delete r.children;
      if (Object.prototype.hasOwnProperty.call(r, 'Children')) delete r.Children;
    });
  }

  return { reloadTree };
}
