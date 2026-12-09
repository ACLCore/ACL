/**
 * Boundary normalizer for UI metadata / config payloads.
 * Converts PascalCase keys from server/test payloads to camelCase once at the seam
 * so downstream Vue components and helpers only read canonical camelCase properties.
 */

const PRESERVE_MAP_KEYS = new Set([
  'extraParams',
  'parameters',
  'queryParams',
  'fillMap',
  'fill',
  'fieldMappings',
  'dictOptions',
  'headers'
]);

function toCamelKey(key) {
  if (!key || typeof key !== 'string') return key;
  const first = key.charCodeAt(0);
  if (first >= 65 && first <= 90) {
    return key.charAt(0).toLowerCase() + key.slice(1);
  }
  return key;
}

function isPlainObject(value) {
  if (value === null || typeof value !== 'object' || Array.isArray(value)) return false;
  if (Object.prototype.toString.call(value) !== '[object Object]') return false;
  const proto = Object.getPrototypeOf(value);
  return proto === null || Object.getPrototypeOf(proto) === null;
}

function normalizeObject(obj, preserveOwnKeys) {
  const out = {};
  const entries = Object.entries(obj);

  // First pass: copy camelCase / preserved keys so explicit camelCase wins on collision.
  for (const [key, val] of entries) {
    const targetKey = preserveOwnKeys ? key : toCamelKey(key);
    if (preserveOwnKeys || targetKey === key) {
      out[targetKey] = normalizeValue(val, PRESERVE_MAP_KEYS.has(targetKey));
    }
  }

  // Second pass: fill from PascalCase keys only when camelCase key is absent or undefined.
  if (!preserveOwnKeys) {
    for (const [key, val] of entries) {
      const targetKey = toCamelKey(key);
      if (targetKey !== key && out[targetKey] === undefined) {
        out[targetKey] = normalizeValue(val, PRESERVE_MAP_KEYS.has(targetKey));
      }
    }
  }

  return out;
}

function normalizeValue(value, preserveOwnKeys = false) {
  if (Array.isArray(value)) {
    return value.map(item => normalizeValue(item, false));
  }
  if (isPlainObject(value)) {
    return normalizeObject(value, preserveOwnKeys);
  }
  return value;
}

export function normalizeMeta(value) {
  return normalizeValue(value, false);
}

export function normalizeUiConfig(raw) {
  const normalized = normalizeMeta(raw || {});
  if (!Array.isArray(normalized.queryProperties)) {
    normalized.queryProperties = [];
  }
  return normalized;
}
