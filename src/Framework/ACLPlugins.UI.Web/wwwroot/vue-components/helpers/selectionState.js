/** Pure state for one picker. No requests and no writes to the host record. */
import { normalizeSelectionKeys } from './selectionValue.js';

export function createSelectionState(initialKeys = []) {
  const initial = normalizeSelectionKeys(initialKeys);
  let version = 0;
  let status = 'idle';
  let keys = [...initial];
  let rows = new Map();
  let unavailable = new Set();
  let error = null;
  const snapshot = () => ({
    version, status, keys: [...keys], rows: new Map(rows),
    unavailableKeys: [...unavailable], error
  });
  return {
    snapshot,
    beginResolve() {
      status = 'loading'; error = null;
      return ++version;
    },
    resolve(token, items, unavailableKeys = []) {
      if (token !== version || status !== 'loading') return false;
      const wanted = new Set(keys);
      const resolved = new Map();
      for (const item of items) {
        const key = String(item.key);
        if (!wanted.has(key) || resolved.has(key)) throw new Error('Invalid resolve response.');
        resolved.set(key, item);
      }
      const missing = new Set(normalizeSelectionKeys(unavailableKeys));
      if ([...missing].some(key => !wanted.has(key) || resolved.has(key))) throw new Error('Invalid unavailable keys.');
      if (keys.some(key => !resolved.has(key) && !missing.has(key))) throw new Error('Incomplete resolve response.');
      rows = resolved; unavailable = missing; status = 'ready'; error = null;
      return true;
    },
    fail(token, failure) {
      if (token !== version || status !== 'loading') return false;
      status = 'error'; error = failure;
      return true;
    },
    setPageSelection(pageItems, checkedKeys) {
      if (status !== 'ready') throw new Error('Selection is not ready.');
      const page = new Map(pageItems.map(item => [String(item.key), item]));
      const checked = new Set(normalizeSelectionKeys(checkedKeys));
      if ([...checked].some(key => !page.has(key))) throw new Error('Checked key is not on page.');
      // A page refresh cannot remove locked, unavailable or off-page values.
      const retained = keys.filter(key => !page.has(key) || unavailable.has(key) || page.get(key).selectable === false || checked.has(key));
      for (const key of checked) {
        const item = page.get(key);
        if (item.selectable === false && !keys.includes(key)) throw new Error('Item is not selectable.');
      }
      keys = [...new Set([...retained, ...[...checked].filter(key => page.get(key).selectable !== false)])];
      for (const item of pageItems) if (keys.includes(String(item.key))) rows.set(String(item.key), item);
      for (const key of rows.keys()) if (!keys.includes(key)) rows.delete(key);
    },
    remove(key) {
      if (status !== 'ready') throw new Error('Selection is not ready.');
      key = String(key); keys = keys.filter(value => value !== key);
      rows.delete(key); unavailable.delete(key);
    },
    confirm() {
      if (status !== 'ready') throw new Error('Selection is not ready.');
      return { keys: [...keys], items: keys.filter(key => rows.has(key)).map(key => rows.get(key)), unavailableKeys: [...unavailable] };
    },
    close() { ++version; status = 'closed'; },
    reset(nextKeys = []) {
      keys = normalizeSelectionKeys(nextKeys); rows = new Map(); unavailable = new Set();
      ++version; status = 'idle'; error = null;
    }
  };
}
