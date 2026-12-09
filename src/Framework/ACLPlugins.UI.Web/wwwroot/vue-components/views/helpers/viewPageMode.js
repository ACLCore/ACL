/**
 * 页面新增与修改的交互编辑模式枚举（与后端 C# EditMode 完全对齐）
 */
export const EditMode = Object.freeze({
  Inline: 0,
  Dialog: 1,
  Tab: 2
});

/**
 * 解析当前页面的编辑模式
 * @param {object} uiConfig
 * @returns {number} EditMode 枚举值 (0: Inline, 1: Dialog, 2: Tab)
 */
export function resolveEditMode(uiConfig) {
  const mode = uiConfig?.editMode ?? uiConfig?.EditMode;
  if (typeof mode === 'number') {
    if (mode === EditMode.Tab) return EditMode.Tab;
    if (mode === EditMode.Dialog) return EditMode.Dialog;
    return EditMode.Inline;
  }
  if (typeof mode === 'string') {
    const lower = mode.toLowerCase();
    if (lower === 'tab') return EditMode.Tab;
    if (lower === 'dialog') return EditMode.Dialog;
    return EditMode.Inline;
  }
  if (uiConfig?.isFormEdit === true || uiConfig?.IsFormEdit === true) return EditMode.Dialog;
  return EditMode.Inline;
}

/** vxe 的行键。必须和实体主键 id/Id 分开：keyField 为空时 vxe 会把 row_N 写进那个字段。 */
export const GRID_ROW_KEY = '_aclRowKey';
const VXE_ROW_KEY = '_X_ROW_KEY';
let gridRowKeySeq = 0;

export function isPresentId(id) {
  if (id === null || id === undefined || id === '') return false;
  if (id === 0 || id === '0') return false;
  return true;
}

/** 行上的库主键。只认属性 id / Id，原样当字符串。 */
export function persistedRowId(row) {
  if (!row || typeof row !== 'object') return null;
  const id = row.id ?? row.Id;
  return isPresentId(id) ? String(id) : null;
}

export function isUnsavedRow(row) {
  return !!row && typeof row === 'object' && persistedRowId(row) == null;
}

/** 给一行填上表格自己的行键。已有主键时用主键的字符串，保证刷新后还是同一行；没有主键时用本地序号。不写 id。 */
export function assignGridRowKey(row) {
  if (!row || typeof row !== 'object') return;
  if (row[GRID_ROW_KEY] != null && row[GRID_ROW_KEY] !== '') return;
  const id = persistedRowId(row);
  row[GRID_ROW_KEY] = id != null ? id : `k${++gridRowKeySeq}`;
}

export function stampGridRowKeys(rows, childrenField = 'children') {
  if (!Array.isArray(rows)) return;
  for (const row of rows) {
    if (!row || typeof row !== 'object') continue;
    assignGridRowKey(row);
    const kids = childrenField && row[childrenField];
    if (Array.isArray(kids)) stampGridRowKeys(kids, childrenField);
  }
}

/** 拼不出合法主键时返回 null，调用方不要发请求。 */
export function entityIdEq(field, id) {
  if (!field || !isPresentId(id)) return null;
  return `${field} eq ${id}`;
}

/** 提交前去掉表格行键。它不是实体字段。 */
export function prepareEntityPayload(row) {
  if (!row || typeof row !== 'object') return row;
  if (Array.isArray(row)) {
    row.forEach(prepareEntityPayload);
    return row;
  }
  const edited = [...(row.__editedChildren || []), ...(row._editedChildProperties || [])];
  const seen = new Set();
  row.__editedChildren = edited.filter(name => {
    const key = String(name).toLowerCase();
    if (seen.has(key)) return false;
    seen.add(key); return true;
  });
  delete row._editedChildProperties;
  delete row[GRID_ROW_KEY];
  delete row[VXE_ROW_KEY];
  for (const value of Object.values(row)) {
    if (Array.isArray(value)) value.forEach(prepareEntityPayload);
  }
  return row;
}

export function isNewTabContext(context) {
  const v = context?.new ?? context?.New;
  return v === '1' || v === true || v === 'true';
}

export function tabEditViewCode(uiConfig, fallbackViewCode) {
  const explicit = uiConfig?.recordViewCode || uiConfig?.RecordViewCode;
  if (explicit && String(explicit).trim()) return String(explicit).trim();
  return fallbackViewCode;
}

export function tabEditUrl(viewCode, id, extras) {
  const code = String(viewCode || '').trim();
  if (!code) return '';
  const params = new URLSearchParams();
  if (isPresentId(id)) params.set('id', String(id));
  else params.set('new', '1');
  if (extras && typeof extras === 'object') {
    Object.entries(extras).forEach(([key, value]) => {
      if (value === null || value === undefined || value === '') return;
      params.set(key, String(value));
    });
  }
  return `/view/${code}?${params.toString()}`;
}

export function partRecordId(masterRow, bindField) {
  if (!masterRow || !bindField) return null;
  const raw = masterRow[bindField]
    ?? masterRow[bindField.charAt(0).toLowerCase() + bindField.slice(1)]
    ?? masterRow[bindField.charAt(0).toUpperCase() + bindField.slice(1)];
  return isPresentId(raw) ? raw : null;
}

export function rendererMode(hasLayout, isRecordView) {
  if (hasLayout) return 'host';
  if (isRecordView) return 'form';
  return 'table';
}

/**
 * 大小写兼容取值。vxe insertAt 会把行上缺的列键补成 null，所以某一侧是 null 时
 * 要继续看另一侧，不能就此返回；false / 0 / '' 都是有效值，原样返回。
 */
export function pickField(row, name) {
  if (!row || !name) return undefined;
  const camel = name.charAt(0).toLowerCase() + name.slice(1);
  const pascal = name.charAt(0).toUpperCase() + name.slice(1);
  let sawNull = false;
  for (const key of [name, camel, pascal]) {
    const val = row[key];
    if (val === undefined) continue;
    if (val === null) { sawNull = true; continue; }
    return val;
  }
  return sawNull ? null : undefined;
}

export function withAttachmentTab(children, show, label = '附件') {
  const list = Array.isArray(children) ? children.slice() : [];
  if (!show) return list;
  const has = list.some(c => String(c?.kind || c?.Kind || '').toLowerCase() === 'attachments');
  if (!has) list.push({ kind: 'attachments', key: 'attachments', label });
  return list;
}

export function isAttachmentsFlag(cfg) {
  return !!(cfg && (cfg.showAttachments || cfg.ShowAttachments));
}

/**
 * 页面声明的新行位置。未声明返回 null，调用方按第一行处理。
 * @returns {'first'|'last'|null}
 */
export function newRowPositionOf(cfg) {
  const raw = cfg?.newRowPosition ?? cfg?.NewRowPosition;
  if (raw == null || raw === '') return null;
  const text = String(raw).trim().toLowerCase();
  if (text === 'last' || text === '1') return 'last';
  if (text === 'first' || text === '0') return 'first';
  return null;
}

/** 按已有行的 sortOrder 给新行一个序号，使保存后仍落在声明的那一头。没有序号时按行数续上。 */
export function sortOrderForInsertedRow(rows, position) {
  const orders = (rows || [])
    .map(row => Number(row?.sortOrder ?? row?.SortOrder))
    .filter(n => Number.isFinite(n));
  if (!orders.length) return (rows?.length || 0) + 1;
  if (position === 'last') return Math.max(...orders) + 1;
  return Math.min(...orders) - 1;
}
