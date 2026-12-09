import { selectedCollectionRows } from './selectionCollection.js';
import { selectionFieldValue } from './selectionDependencies.js';
import { serializeSelectionValue } from './selectionValue.js';

function hostField(host, field) {
  return selectionFieldValue(host, field);
}

export function selectionParameters(binding, host) {
  const parameters = {}, missing = [];
  for (const mapping of binding.parameterMappings || []) {
    const value = mapping.field === '' ? mapping.value : hostField(host, mapping.field);
    if (value === undefined || value === null || (typeof value === 'string' && value.trim() === '')) {
      if (mapping.required) missing.push(mapping.field);
    } else parameters[mapping.parameter] = value;
  }
  return { parameters, missing };
}

function fillSourceValue(row, source) {
  if (!row || !source) return { found: false, value: undefined };
  const direct = selectionFieldValue(row, source);
  if (direct !== undefined) return { found: true, value: direct };
  // selectionFieldValue 把「有键但值为 undefined」和「无键」都收成 undefined；回填要区分有没有这个公共字段。
  for (const key of [source, source[0].toLowerCase() + source.slice(1), source[0].toUpperCase() + source.slice(1)]) {
    if (Object.prototype.hasOwnProperty.call(row, key)) return { found: true, value: row[key] };
  }
  const match = Object.keys(row).find(key => key.toLowerCase() === String(source).toLowerCase());
  if (match) return { found: true, value: row[match] };
  return { found: false, value: undefined };
}

/** 目录行常被 Vue 做成 Proxy；structuredClone 会抛错，确认被吞掉后表现为「选了但不回填」。 */
function cloneFillValue(value) {
  if (value === null || typeof value !== 'object') return value;
  try {
    return structuredClone(value);
  } catch {
    return JSON.parse(JSON.stringify(value));
  }
}

export function selectionEdit(binding, result, existing = []) {
  const value = binding.storage === 'collection' ? selectedCollectionRows(existing, result, binding)
    : serializeSelectionValue(result.keys, binding.storage || 'scalar', binding.separator || ',');
  const updates = {};
  if ((binding.fillMappings || []).length && (result.keys.length > 1 || result.unavailableKeys.length))
    throw new Error('Cannot fill scalar fields from multiple or unavailable selections.');
  if (binding.displayField) {
    const labels = new Map(result.items.map(item => [String(item.key), item.label]));
    updates[binding.displayField] = result.keys.map(key => labels.get(String(key)) || key).join('、');
  }
  const row = result.items[0]?.data ?? result.items[0]?.Data;
  for (const mapping of binding.fillMappings || []) {
    if (!row) {
      updates[mapping.target] = mapping.clearValue ?? null;
      continue;
    }
    const read = fillSourceValue(row, mapping.source);
    if (!read.found) throw new Error(`Missing public fill field: ${mapping.source}`);
    updates[mapping.target] = cloneFillValue(read.value);
  }
  return { value, updates, keys: [...result.keys] };
}

export function collectionSelectionKeys(rows, binding) {
  if (!Array.isArray(rows)) throw new Error('集合选择需要完整的行数组');
  return rows.map(row => {
    const key = selectionFieldValue(row, binding.matchField);
    if (key == null || String(key).trim() === '') throw new Error('集合缺少选择匹配值');
    return String(key);
  });
}

export function isSelectionCollectionComplete(row, binding) {
  const id = selectionFieldValue(row, 'id');
  return row?.isNew || row?._isNew || id == null || id === '' || String(id) === '0'
    || (row?._editedChildProperties || []).some(field => field.toLowerCase() === binding.targetField.toLowerCase());
}
