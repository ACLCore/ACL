/**
 * Read page metadata at the browser boundary.
 * The server contract currently accepts both camelCase and PascalCase names.
 */
export function propertyNameOf(meta) {
  return meta?.propertyName || meta?.PropertyName || '';
}

export function editorTypeOf(meta, fallback = 'text') {
  const value = meta?.editorType || meta?.EditorType || fallback;
  return String(value || fallback).toLowerCase();
}

export function labelOf(meta) {
  return meta?.label || meta?.Label || propertyNameOf(meta);
}

export function enumOptionsOf(meta) {
  const options = meta?.enumOptions || meta?.EnumOptions;
  return Array.isArray(options) ? options : [];
}

export function isMultiSelectOf(meta) {
  return !!(meta?.isMultiSelect || meta?.IsMultiSelect);
}
