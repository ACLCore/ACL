import { normalizeMeta } from './normalizeMeta.js';

const NUMERIC_OP_MAP = {
  0: 'eq', 1: 'neq', 2: 'gt', 3: 'ge', 4: 'lt', 5: 'le',
  6: 'like', 7: 'startswith', 8: 'endswith', 9: 'in'
};

const NAMED_OP_MAP = {
  equal: 'eq',
  notequal: 'neq',
  greaterthan: 'gt',
  greaterthanorequal: 'ge',
  lessthan: 'lt',
  lessthanorequal: 'le',
  like: 'like',
  startswith: 'startswith',
  endswith: 'endswith',
  in: 'in'
};

export function quoteFilterValue(val) {
  if (val === true || val === false) return String(val);
  const s = val === null || val === undefined ? '' : String(val);
  if (s === '') return null;
  if (/^-?\d+(\.\d+)?$/.test(s)) return s;
  if (s === 'true' || s === 'false') return s;
  return `'${s.replace(/'/g, "''")}'`;
}

export function hasQueryValue(val) {
  if (val === false || val === 0) return true;
  if (val === null || val === undefined || val === '') return false;
  if (Array.isArray(val)) return val.length > 0;
  return true;
}

export function appendColumnFilters(filterParts, columnFilters) {
  const map = columnFilters || {};
  Object.keys(map).forEach(field => {
    const quoted = (map[field] || []).map(v => quoteFilterValue(v)).filter(v => v !== null);
    if (!quoted.length) return;
    if (quoted.length === 1) filterParts.push(`${field} eq ${quoted[0]}`);
    else filterParts.push(`${field} in ${quoted.join(',')}`);
  });
}

export function appendPageScopedFilters(filterParts, { search = '', filterTreeMeta = null, uiConfig = null, treeSelectedId = null } = {}) {
  const pageQuery = search ? new URLSearchParams(search) : null;
  const meta = normalizeMeta(filterTreeMeta);
  const cfg = normalizeMeta(uiConfig) || {};
  const param = meta?.filterParameter || 'treeCategoryId';
  const declared = cfg.filterParameters || [];
  declared.forEach(name => {
    if (!pageQuery || name.toLowerCase() === param.toLowerCase()) return;
    const val = pageQuery.get(name);
    if (val) filterParts.push(`${name} eq '${String(val).replace(/'/g, "''")}'`);
  });
  if (treeSelectedId !== null && treeSelectedId !== undefined && treeSelectedId !== '') {
    const quotedTree = quoteFilterValue(treeSelectedId);
    if (quotedTree !== null) filterParts.push(`${param} eq ${quotedTree}`);
  }
}

export function appendQueryPropertyFilters(filterParts, queryParams, queryProperties) {
  if (!queryParams || !Array.isArray(queryProperties)) return;
  queryProperties.forEach(rawProp => {
    const qProp = normalizeMeta(rawProp);
    const k = qProp?.propertyName;
    if (!k) return;
    const editorType = qProp.editorType;
    if (editorType === 'DateRange' || editorType === 'DateTimeRange') {
      const startVal = queryParams[k + '_start'];
      const endVal = queryParams[k + '_end'];
      if (startVal) {
        const formatted = startVal.includes('T') ? startVal.replace('T', ' ') : (startVal.includes(' ') ? startVal : `${startVal} 00:00:00`);
        filterParts.push(`${k} ge ${formatted}`);
      }
      if (endVal) {
        const formatted = endVal.includes('T') ? (endVal.length === 16 ? `${endVal.replace('T', ' ')}:59` : endVal.replace('T', ' ')) : (endVal.includes(' ') ? endVal : `${endVal} 23:59:59`);
        filterParts.push(`${k} le ${formatted}`);
      }
      return;
    }
    const rawVal = queryParams[k];
    if (!hasQueryValue(rawVal)) return;
    let op = qProp.queryOperator;
    if (typeof op === 'number') {
      op = NUMERIC_OP_MAP[op] || 'eq';
    } else {
      const lowered = (op || 'eq').toLowerCase();
      op = NAMED_OP_MAP[lowered] || lowered;
    }
    if (op === 'in') {
      const parts = (Array.isArray(rawVal) ? rawVal : String(rawVal).split(','))
        .map(v => quoteFilterValue(typeof v === 'string' ? v.trim() : v))
        .filter(v => v !== null);
      if (parts.length) filterParts.push(`${k} in (${parts.join(',')})`);
      return;
    }
    let val = Array.isArray(rawVal) ? rawVal.join(',') : rawVal;
    if (typeof val === 'string') val = val.trim();
    if (!hasQueryValue(val)) return;
    if (op === 'like') {
      filterParts.push(`contains(${k},'${String(val).replace(/'/g, "''")}')`);
    } else {
      const quoted = quoteFilterValue(val);
      if (quoted !== null) filterParts.push(`${k} ${op} ${quoted}`);
    }
  });
}
