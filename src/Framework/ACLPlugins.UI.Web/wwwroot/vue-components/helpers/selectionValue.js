/** Selection values are strings internally; storage conversion is explicit. */
export function normalizeSelectionKeys(values) {
  if (!Array.isArray(values)) throw new TypeError('Selection keys must be an array.');
  const keys = values.filter(value => value !== null && value !== undefined).map(value => {
    if (typeof value !== 'string' && typeof value !== 'number') throw new TypeError('Invalid selection key.');
    if (typeof value === 'number' && !Number.isSafeInteger(value)) throw new TypeError('Numeric selection keys must be safe integers.');
    return String(value).trim();
  }).filter(Boolean);
  return [...new Set(keys)];
}
export function parseSelectionValue(value, storage = 'array', separator = ',') {
  if (storage === 'delimited') {
    if (typeof separator !== 'string' || !separator.length) throw new TypeError('Separator is required.');
    if (value == null || value === '') return [];
    if (typeof value !== 'string') throw new TypeError('Delimited storage requires text.');
    return normalizeSelectionKeys(value.split(separator));
  }
  if (storage === 'array') return normalizeSelectionKeys(value == null ? [] : value);
  if (storage === 'scalar') return normalizeSelectionKeys(value == null ? [] : [value]);
  throw new TypeError('Unknown selection storage.');
}
export function serializeSelectionValue(values, storage = 'array', separator = ',') {
  const keys = normalizeSelectionKeys(values);
  if (storage === 'array') return keys;
  if (storage === 'scalar') {
    if (keys.length > 1) throw new TypeError('Single selection cannot contain multiple keys.');
    return keys[0] ?? null;
  }
  if (storage === 'delimited') {
    if (typeof separator !== 'string' || !separator.length) throw new TypeError('Separator is required.');
    if (keys.some(key => key.includes(separator))) throw new TypeError('Selection key contains separator.');
    return keys.join(separator);
  }
  throw new TypeError('Unknown selection storage.');
}
