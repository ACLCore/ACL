/**
 * 模型定义页的列和保存载荷。表格行为统一在 PageListView，写入在 UpdateContentType / UpdateContentField。
 */

const tr = (s, ...args) => (window.AclI18n && window.AclI18n.t) ? window.AclI18n.t(s, ...args) : s;

export function choiceOptions(list, valueKey, labelKey) {
  return (list || []).map(item => ({
    value: item[valueKey] ?? '',
    label: tr(item[labelKey] || item[valueKey] || '(无)')
  }));
}

export function safeName(name) {
  const trimmed = String(name || '').trim();
  if (!trimmed) return '';
  return trimmed.charAt(0).toUpperCase() + trimmed.slice(1);
}

function editable(canManage, column) {
  if (!canManage) return { ...column, isReadonly: true };
  return column;
}

export function modelColumns(groupOptions, canManage) {
  return [
    editable(canManage, { propertyName: 'name', label: tr('模型编码'), isRequired: true, width: 150, editorType: 'Text', isReadonlyOnUpdate: true }),
    editable(canManage, { propertyName: 'displayName', label: tr('显示名称'), isRequired: true, width: 160, editorType: 'Text' }),
    editable(canManage, {
      propertyName: 'groupKey',
      label: tr('所属目录'),
      width: 180,
      editorType: 'Dropdown',
      enumOptions: choiceOptions(groupOptions, 'key', 'label')
    }),
    { propertyName: 'fieldsCount', label: tr('字段数'), width: 80, isReadonly: true },
    editable(canManage, { propertyName: 'creatable', label: tr('允许新建'), width: 90, editorType: 'Bool' }),
    editable(canManage, { propertyName: 'listable', label: tr('出现在列表'), width: 100, editorType: 'Bool' }),
    editable(canManage, { propertyName: 'description', label: tr('说明'), minWidth: 180, editorType: 'Text' })
  ];
}

export function fieldColumns(fieldTypeOptions, canManage) {
  return [
    editable(canManage, { propertyName: 'name', label: tr('字段编码'), isRequired: true, width: 140, editorType: 'Text', isReadonlyOnUpdate: true }),
    editable(canManage, { propertyName: 'displayName', label: tr('显示名称'), isRequired: true, width: 160, editorType: 'Text' }),
    editable(canManage, {
      propertyName: 'fieldTypeName',
      label: tr('字段类型'),
      width: 120,
      editorType: 'Dropdown',
      enumOptions: choiceOptions(fieldTypeOptions, 'value', 'label'),
      isReadonlyOnUpdate: true
    }),
    editable(canManage, { propertyName: 'required', label: tr('必填'), width: 70, editorType: 'Bool' }),
    editable(canManage, { propertyName: 'defaultValue', label: tr('默认值'), width: 140, editorType: 'Text' }),
    { propertyName: 'component', label: tr('所属组件'), width: 120, isReadonly: true },
    editable(canManage, { propertyName: 'description', label: tr('说明'), minWidth: 180, editorType: 'Text' })
  ];
}

export function newModelRow(groupKey) {
  return {
    isNew: true,
    id: 'new-type-' + Date.now(),
    name: '',
    displayName: '',
    description: '',
    creatable: true,
    listable: true,
    groupKey: groupKey || '',
    fieldsCount: 0,
    categoryPath: ''
  };
}

export function newFieldRow(partName, fieldType) {
  return {
    isNew: true,
    id: 'new-field-' + Date.now(),
    name: '',
    displayName: '',
    fieldTypeName: fieldType || 'TextField',
    required: false,
    defaultValue: '',
    component: '基础模型',
    description: '',
    partName: partName || ''
  };
}

export function modelPayload(row) {
  const name = safeName(row.name);
  return {
    isNew: !!row.isNew,
    name,
    displayName: String(row.displayName || '').trim() || name,
    description: row.description || '',
    creatable: !!row.creatable,
    listable: !!row.listable,
    groupKey: row.groupKey || ''
  };
}

export function fieldPayload(row) {
  const name = safeName(row.name);
  return {
    isNew: !!row.isNew,
    partName: row.partName,
    name,
    displayName: String(row.displayName || '').trim() || name,
    fieldType: row.fieldTypeName || 'TextField',
    required: !!row.required,
    defaultValue: row.defaultValue || '',
    description: row.description || ''
  };
}
