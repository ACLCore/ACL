// One cascade contract for table cells, forms, and selection display.
export function selectionFieldValue(row, field) {
  if (!row || !field) return undefined;
  let sawNull = false;
  for (const key of [field, field[0].toLowerCase() + field.slice(1), field[0].toUpperCase() + field.slice(1)]) {
    if (key in Object.prototype) continue;
    const value = row[key];
    if (value === null) { sawNull = true; continue; }
    if (value !== undefined) return value;
  }
  return sawNull ? null : undefined;
}
export function selectionDependencies(prop) {
  const fields = [...(prop?.dependsOn || prop?.DependsOn || []),
    ...(prop?.selection?.parameterMappings || []).map(mapping => mapping.field).filter(Boolean)];
  const seen = new Set();
  return fields.filter(field => {
    const key = String(field).toLowerCase();
    if (seen.has(key)) return false;
    seen.add(key);
    return true;
  });
}
export function missingSelectionDependencies(prop, row) {
  const requiredParameters = new Set((prop?.selection?.parameterMappings || [])
    .filter(mapping => mapping.required).map(mapping => String(mapping.field).toLowerCase()));
  return selectionDependencies(prop).filter(field => {
    if (!requiredParameters.has(String(field).toLowerCase())
      && !(prop?.dependsOn || prop?.DependsOn || []).some(dependency => String(dependency).toLowerCase() === String(field).toLowerCase())) return false;
    const value = selectionFieldValue(row, field);
    return value == null || String(value).trim() === '';
  });
}
export function writeSelectionField(row, field, value) {
  for (const key of new Set([field, field[0].toLowerCase() + field.slice(1), field[0].toUpperCase() + field.slice(1)])) {
    if (key === field || Object.prototype.hasOwnProperty.call(row, key)) row[key] = value;
  }
}
export function clearDependentSelections(row, properties, changedField) {
  const visited = new Set([String(changedField).toLowerCase()]);
  const queue = [changedField], cleared = [];
  while (queue.length) {
    const upstream = String(queue.shift()).toLowerCase();
    for (const prop of properties || []) {
      if (!selectionDependencies(prop).some(field => String(field).toLowerCase() === upstream)) continue;
      const field = prop.propertyName || prop.PropertyName;
      if (!field || visited.has(field.toLowerCase())) continue;
      visited.add(field.toLowerCase());
      writeSelectionField(row, field, prop.selection?.multiple ? [] : null);
      if (prop.selection?.storage === 'delimited') writeSelectionField(row, field, '');
      markSelectionCollectionEdited(row, prop);
      if (prop.selection?.displayField) writeSelectionField(row, prop.selection.displayField, '');
      for (const mapping of prop.selection?.fillMappings || []) {
        if (mapping.target.toLowerCase() !== String(changedField).toLowerCase())
          writeSelectionField(row, mapping.target, mapping.clearValue ?? null);
      }
      cleared.push(field);
      queue.push(field);
    }
  }
  return cleared;
}

export function markSelectionCollectionEdited(row, prop) {
  if (prop?.selection?.storage !== 'collection') return;
  const field = prop.propertyName || prop.PropertyName || prop.selection.targetField;
  row._editedChildProperties = [...new Set([...(row._editedChildProperties || []).map(name => name.toLowerCase()), field.toLowerCase()])];
}
