import { pickField } from './viewPageMode.js';

// ==========================================================
// 表格尺寸规范常量（集中统一管理，杜绝模板硬编码魔法数字）
// ==========================================================
export const TABLE_COLUMN_DEFAULTS = Object.freeze({
  /** 全局兜底默认最小列宽 (px)，确保 4~5 个汉字及星号完整展示不截断 */
  DEFAULT_MIN_WIDTH: 75,

  /** 各列类型对应的最小列宽字典 (px) */
  MIN_WIDTH_MAP: {
    Bool: 50,
    Checkbox: 50,
    Switch: 50,
    Image: 50,
    Number: 60,
    Amount: 70,
    Dropdown: 60,
    Enum: 60,
    Memo: 60,
    Selection: 60,
    // 时间与日期类型（保证时间文字与右侧排序/过滤图标不被压缩截断）
    Time: 75,
    Date: 85,
    DateTime: 130,
    DateRange: 130,
    DateTimeRange: 160
  },

  /** 具有显式固定初始宽度的列类型字典 (px) */
  DEFAULT_WIDTH_MAP: {
    Bool: 80,
    Checkbox: 80,
    Switch: 80,
    Image: 72,
    Amount: 100,
    // 时间与日期类型初始显示宽度
    Time: 90,
    Date: 110,
    DateTime: 160,
    DateRange: 180,
    DateTimeRange: 220
  }
});

export function normalizeEditorTypeKey(rawType) {
  if (!rawType) return '';
  const s = String(rawType).trim().toLowerCase();
  if (s === 'bool' || s === 'boolean') return 'Bool';
  if (s === 'checkbox') return 'Checkbox';
  if (s === 'switch') return 'Switch';
  if (s === 'image') return 'Image';
  if (s === 'number') return 'Number';
  if (s === 'amount') return 'Amount';
  if (s === 'dropdown') return 'Dropdown';
  if (s === 'enum') return 'Enum';
  if (s === 'memo') return 'Memo';
  if (s === 'selection') return 'Selection';
  if (s === 'datetime' || s === 'timestamp') return 'DateTime';
  if (s === 'date') return 'Date';
  if (s === 'time') return 'Time';
  if (s === 'datetimerange') return 'DateTimeRange';
  if (s === 'daterange') return 'DateRange';
  return rawType;
}


/** 解析列的最小宽度（优先使用后端/自定义 MinWidth，其次走类型规范字典，最终走默认保底值） */
export function resolveColumnMinWidth(col) {
  const explicit = col?.minWidth ?? col?.MinWidth;
  const num = Number(explicit);
  if (Number.isFinite(num) && num > 0) {
    return num;
  }
  const rawType = col?.selection ? 'Selection' : (col?.editorType || col?.EditorType || '');
  const key = normalizeEditorTypeKey(rawType);
  return TABLE_COLUMN_DEFAULTS.MIN_WIDTH_MAP[key] ?? TABLE_COLUMN_DEFAULTS.DEFAULT_MIN_WIDTH;
}

/** 解析列的初始宽度（优先使用持久化 width / 后端 Width，其次走类型默认值，未指定则返回 null 走自适应） */
export function resolveColumnWidth(col) {
  const explicit = col?.width ?? col?.Width;
  const num = Number(explicit);
  if (Number.isFinite(num) && num > 0) {
    return num;
  }
  const rawType = col?.editorType || col?.EditorType || '';
  const key = normalizeEditorTypeKey(rawType);
  return TABLE_COLUMN_DEFAULTS.DEFAULT_WIDTH_MAP[key] ?? null;
}

/** 大小写兼容取值（底层复用 viewPageMode.pickField，返回值兜底为 null） */
export function getRowValue(row, propName) {
  if (!row || !propName) return null;
  const val = pickField(row, propName);
  return val !== undefined ? val : null;
}

export function isBoolChecked(row, propName) {
  if (!row || !propName) return false;
  const val = getRowValue(row, propName);
  return val === true || val === 1 || val === '1' || val === 'true' || val === 'True';
}

const DEFAULT_SITE_TIME = { timeZone: 'Asia/Shanghai', dateFormat: 'yyyy-MM-dd HH:mm:ss' };

export function getSiteTimeConfig() {
  const cfg = typeof window !== 'undefined' ? window.__aclSiteTime : null;
  return {
    timeZone: (cfg && cfg.timeZone) || DEFAULT_SITE_TIME.timeZone,
    dateFormat: (cfg && cfg.dateFormat) || DEFAULT_SITE_TIME.dateFormat
  };
}

function hasExplicitTimeZone(val) {
  return typeof val === 'string' && /([zZ]|[+-]\d{2}(?::?\d{2})?)$/.test(val.trim());
}

function extractPartsInTimeZone(d, timeZone) {
  const pad = n => String(n).padStart(2, '0');
  try {
    const parts = new Intl.DateTimeFormat('en-US', {
      timeZone,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hour12: false,
      hourCycle: 'h23'
    }).formatToParts(d);
    const map = {};
    for (const p of parts) map[p.type] = p.value;
    const hh = map.hour === '24' ? '00' : map.hour;
    return { YYYY: map.year, MM: map.month, DD: map.day, HH: hh, mm: map.minute, ss: map.second };
  } catch {
    return {
      YYYY: String(d.getFullYear()),
      MM: pad(d.getMonth() + 1),
      DD: pad(d.getDate()),
      HH: pad(d.getHours()),
      mm: pad(d.getMinutes()),
      ss: pad(d.getSeconds())
    };
  }
}

function resolveDisplayParts(val) {
  if (val === null || val === undefined || val === '') return null;

  // 没有显式时区后缀的字符串（如纯日期 2026-11-29）按原值解析，不做时区偏移
  if (typeof val === 'string' && !hasExplicitTimeZone(val)) {
    const m = val.trim().match(/^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2})(?::(\d{2}))?)?/);
    if (m) {
      return {
        YYYY: m[1],
        MM: m[2],
        DD: m[3],
        HH: m[4] || '00',
        mm: m[5] || '00',
        ss: m[6] || '00'
      };
    }
    const t = val.trim().match(/^(\d{2}):(\d{2})(?::(\d{2}))?$/);
    if (t) {
      return { YYYY: '1970', MM: '01', DD: '01', HH: t[1], mm: t[2], ss: t[3] || '00' };
    }
  }

  const d = val instanceof Date ? val : new Date(val);
  if (isNaN(d.getTime())) return null;
  const { timeZone } = getSiteTimeConfig();
  return extractPartsInTimeZone(d, timeZone);
}

export function formatDateValue(val, type, fmt) {
  const parts = resolveDisplayParts(val);
  if (!parts) return val;
  const { YYYY, MM, DD, HH, mm, ss } = parts;
  const h24 = Number(HH);
  const isPm = h24 >= 12;
  const hh = String(h24 % 12 || 12).padStart(2, '0');
  const lang = (typeof document !== 'undefined' && document.documentElement?.lang) || 'zh-CN';
  const tt = lang.toLowerCase().startsWith('zh') ? (isPm ? '下午' : '上午') : (isPm ? 'PM' : 'AM');

  const applyTemplate = tpl => tpl
    .replace(/yyyy/gi, YYYY)
    .replace(/MM/g, MM)
    .replace(/dd/gi, DD)
    .replace(/HH/g, HH)
    .replace(/hh/g, hh)
    .replace(/mm/g, mm)
    .replace(/ss/g, ss)
    .replace(/tt/g, tt);

  const siteFmt = getSiteTimeConfig().dateFormat;
  const is12Hour = Boolean(siteFmt && siteFmt.includes('hh'));

  if (fmt && (fmt.toLowerCase() === 'date' || fmt.toLowerCase() === 'dateonly')) {
    type = 'Date';
    fmt = '';
  } else if (fmt && (fmt.toLowerCase() === 'time' || fmt.toLowerCase() === 'timeonly')) {
    return is12Hour ? `${hh}:${mm}:${ss} ${tt}` : `${HH}:${mm}:${ss}`;
  }

  if (fmt) {
    return applyTemplate(fmt);
  }

  if (type === 'Date') {
    const dateOnlyFmt = siteFmt ? siteFmt.replace(/\s*[Hh]+:mm(?::ss)?(?:\s*tt)?\s*$/i, '').trim() : '';
    if (dateOnlyFmt && dateOnlyFmt !== 'yyyy-MM-dd') {
      return applyTemplate(dateOnlyFmt);
    }
    return `${YYYY}-${MM}-${DD}`;
  }
  if (type === 'Time') return is12Hour ? `${hh}:${mm} ${tt}` : `${HH}:${mm}`;

  if (siteFmt && siteFmt !== 'yyyy-MM-dd HH:mm:ss') {
    return applyTemplate(siteFmt);
  }
  return `${YYYY}-${MM}-${DD} ${HH}:${mm}:${ss}`;
}

export function toSiteInputValue(val, type) {
  if (!val) return '';
  const t = (type || '').toLowerCase();
  const parts = resolveDisplayParts(val);
  if (!parts) {
    const raw = String(val);
    if (t === 'datetime') return raw.slice(0, 16).replace(' ', 'T');
    if (t === 'time') return raw.slice(0, 5);
    return raw.slice(0, 10);
  }
  if (t === 'time') return `${parts.HH}:${parts.mm}`;
  if (t === 'datetime') return `${parts.YYYY}-${parts.MM}-${parts.DD}T${parts.HH}:${parts.mm}`;
  return `${parts.YYYY}-${parts.MM}-${parts.DD}`;
}

export function fromSiteInputValue(val, type) {
  if (!val) return null;
  const t = (type || '').toLowerCase();
  if (t !== 'datetime') return val;
  const m = String(val).trim().match(/^(\d{4})-(\d{2})-(\d{2})[T ](\d{2}):(\d{2})(?::(\d{2}))?$/);
  if (!m) return val;
  const [, y, M, d, H, min, s] = m;
  const { timeZone } = getSiteTimeConfig();
  const targetUtc = Date.UTC(Number(y), Number(M) - 1, Number(d), Number(H), Number(min), Number(s || '0'));
  let utcMs = targetUtc;
  for (let i = 0; i < 2; i++) {
    const p = extractPartsInTimeZone(new Date(utcMs), timeZone);
    const localAsUtc = Date.UTC(Number(p.YYYY), Number(p.MM) - 1, Number(p.DD), Number(p.HH), Number(p.mm), Number(p.ss));
    const diff = localAsUtc - targetUtc;
    if (diff === 0) break;
    utcMs -= diff;
  }
  return new Date(utcMs).toISOString();
}

export function formatCellDisplay(val, col) {
  if (val === null || val === undefined || val === '') return '';
  const type = col?.editorType || col?.EditorType || '';
  const fmt = col?.format || col?.Format || '';
  const fmtLower = fmt ? fmt.toLowerCase() : '';
  if (type === 'Date' || type === 'DateTime' || type === 'Time'
      || fmtLower === 'date' || fmtLower === 'dateonly' || fmtLower === 'time' || fmtLower === 'timeonly'
      || (fmt && (fmt.includes('yy') || fmt.includes('HH') || fmt.includes('hh') || fmt.includes('mm')))) {
    return formatDateValue(val, type, fmt);
  }
  const rawNum = typeof val === 'number' ? val : (val !== '' && !isNaN(Number(val)) ? Number(val) : null);
  if (rawNum !== null && fmt) {
    if (fmt.startsWith('N') || fmt.startsWith('n')) {
      const digits = parseInt(fmt.slice(1), 10) || 2;
      return rawNum.toLocaleString(undefined, { minimumFractionDigits: digits, maximumFractionDigits: digits });
    }
    if (fmt.startsWith('C') || fmt.startsWith('c')) {
      const digits = parseInt(fmt.slice(1), 10) || 2;
      return rawNum.toLocaleString(undefined, { style: 'currency', currency: 'CNY', minimumFractionDigits: digits, maximumFractionDigits: digits });
    }
    if (fmt.startsWith('P') || fmt.startsWith('p')) {
      const digits = parseInt(fmt.slice(1), 10) || 2;
      return `${(rawNum * 100).toFixed(digits)}%`;
    }
    if (fmt.includes('0.') || fmt.includes('#.')) {
      const digits = fmt.split('.')[1].length;
      return rawNum.toFixed(digits);
    }
  }
  return val;
}

export function cellInputType(col) {
  const t = (col?.editorType || col?.EditorType || '').toLowerCase();
  if (t === 'number' || t === 'amount') return 'number';
  if (t === 'datetime') return 'datetime-local';
  if (t === 'time') return 'time';
  if (t === 'date') return 'date';
  return 'text';
}

export function formatCellInputValue(val, col) {
  const t = (col?.editorType || col?.EditorType || '');
  if (t === 'Date' || t === 'DateTime' || t === 'Time') {
    return toSiteInputValue(val, t);
  }
  return val;
}

export function getEnumOptions(col, dictCache = {}) {
  if (!col) return [];
  const propName = col.propertyName || col.PropertyName;
  const camel = propName ? (propName.charAt(0).toLowerCase() + propName.slice(1)) : '';
  
  const inlineOpts = col.enumOptions || col.EnumOptions;
  if (inlineOpts && Array.isArray(inlineOpts) && inlineOpts.length > 0) {
    return inlineOpts.map(o => ({
      label: o.label || o.Label || o.name || o.Name || o.key || o.Key || String(o.value ?? o.Value),
      value: o.value !== undefined ? o.value : o.Value,
      key: o.key || o.Key || o.name || o.Name
    }));
  }

  if (propName && dictCache && dictCache[propName]) return dictCache[propName];
  if (camel && dictCache && dictCache[camel]) return dictCache[camel];
  if (col.dictCode && dictCache && dictCache[col.dictCode]) return dictCache[col.dictCode];

  return [];
}

export function getEnumLabel(propertyName, val, col, dictCache = {}) {
  if (val === null || val === undefined || val === '') return '';
  const options = col ? getEnumOptions(col, dictCache) : (() => {
    const camel = propertyName ? (propertyName.charAt(0).toLowerCase() + propertyName.slice(1)) : '';
    return (dictCache && (dictCache[propertyName] || dictCache[camel])) || [];
  })();
  
  const valStr = String(val).trim();
  const valLower = valStr.toLowerCase();

  const matched = options.find(o => {
    const oValStr = String(o.value !== undefined ? o.value : '').trim();
    const oKeyStr = String(o.key || o.name || '').trim().toLowerCase();
    const oLabelStr = String(o.label || '').trim().toLowerCase();
    return oValStr === valStr || oKeyStr === valLower || oLabelStr === valLower;
  });

  return matched ? matched.label : val;
}

export function getColumnTitle(col) {
  if (!col) return '';
  const label = col.label || col.Label || col.title || col.Title || col.propertyName || col.field || '';
  const isReq = col.isRequired || col.IsRequired;
  return isReq ? `* ${label}` : label;
}

export function getColumnAlign(col) {
  if (!col) return 'left';
  const explicit = col.align || col.Align;
  if (explicit) return explicit;
  if (col.editorType === 'Number' || col.editorType === 'Amount') return 'right';
  if (col.editorType === 'Date' || col.editorType === 'DateTime' || col.editorType === 'Time' || col.editorType === 'Bool') return 'center';
  return 'left';
}

export function mapTemplateToEditorType(template) {
  const t = String(template || '').toLowerCase();
  if (t === 'checkbox' || t === 'status' || t === 'bool') return 'Bool';
  if (t === 'select') return 'Dropdown';
  if (t === 'number') return 'Number';
  if (t === 'input') return 'Text';
  if (t === 'image') return 'Image';
  if (t === 'tag') return 'Tag';
  if (t === 'code') return 'Code';
  if (t === 'selection') return 'Selection';
  if (t === 'actions') return 'Actions';
  return '';
}

export function normalizeTableColumn(col) {
  if (!col) return null;
  const template = col.template || col.Template || '';
  const type = col.type || col.Type || '';
  const field = col.field || col.Field || col.propertyName || col.PropertyName || '';
  const editorType = col.editorType || col.EditorType || mapTemplateToEditorType(template) || '';
  const options = col.options || col.Options || col.enumOptions || col.EnumOptions;
  const isReadonly = !!(col.readonly || col.Readonly || col.isReadonly || col.IsReadonly);
  const label = col.label || col.Label || col.title || col.Title || field;
  return {
    ...col,
    field,
    propertyName: col.propertyName || col.PropertyName || field,
    title: col.title || col.Title || label,
    label,
    width: col.width ?? col.Width,
    minWidth: col.minWidth ?? col.MinWidth,
    align: col.align || col.Align,
    headerAlign: col.headerAlign || col.HeaderAlign,
    sortable: col.sortable ?? col.Sortable ?? col.isSortable ?? col.IsSortable,
    mergeCells: (col.mergeCells ?? col.MergeCells) === true,
    type,
    template,
    editorType,
    options,
    enumOptions: col.enumOptions || col.EnumOptions || options,
    actions: col.actions || col.Actions || [],
    placeholder: col.placeholder || col.Placeholder || '',
    min: col.min ?? col.Min,
    max: col.max ?? col.Max,
    className: col.className || col.ClassName || '',
    cellComponent: col.cellComponent || col.CellComponent || '',
    linkUrlTemplate: col.linkUrlTemplate || col.LinkUrlTemplate || '',
    linkTitleTemplate: col.linkTitleTemplate || col.LinkTitleTemplate || '',
    linkTarget: col.linkTarget || col.LinkTarget || '',
    valueField: col.valueField || col.ValueField || '',
    displayField: col.displayField || col.DisplayField || '',
    readonly: isReadonly,
    isReadonly,
    isMultiSelect: !!(col.isMultiSelect || col.IsMultiSelect),
    fixed: col.fixed || col.Fixed || ((col.isFixedColumn || col.IsFixedColumn) ? 'left' : null),
    tooltip: col.info || col.Info || col.tooltip || col.Tooltip || '',
    infoPlacement: col.infoPlacement || col.InfoPlacement || 'top',
    treeNode: !!(col.treeNode || col.TreeNode || col.isTreeNode || col.IsTreeNode)
  };
}

export function resolveColumnKind(col) {
  if (!col) return 'text';
  const type = String(col.type || '').toLowerCase();
  if (type === 'seq') return 'seq';
  const template = String(col.template || '').toLowerCase();
  if (template === 'actions') return 'actions';
  if (template === 'tag') return 'tag';
  if (template === 'code') return 'code';
  if (template === 'custom' || col.cellComponent) return 'custom';
  if (template === 'link' || col.linkUrlTemplate) return 'link';
  const editor = col.editorType || '';
  if (template === 'checkbox' || template === 'status' || template === 'bool'
    || editor === 'Bool' || editor === 'Checkbox' || editor === 'Switch') return 'bool';
  if (editor === 'Image' || template === 'image') return 'image';
  if (editor === 'Dropdown' || editor === 'Enum' || editor === 'Memo' || template === 'select') return 'dropdown';
  if (col.selection) return 'selection';
  if (editor === 'Number' || template === 'number') return 'number';
  return 'text';
}

export function columnHasEditRender(col) {
  if (!col) return false;
  if (col.isReadonly || col.readonly) return false;
  const kind = resolveColumnKind(col);
  if (kind === 'seq' || kind === 'actions' || kind === 'tag' || kind === 'code' || kind === 'selection' || kind === 'link') return false;
  if (kind === 'bool' || kind === 'image' || kind === 'dropdown' || kind === 'custom') return true;
  if (col.editorType && col.editorType !== 'Text') return true;
  const template = String(col.template || '').toLowerCase();
  return template === 'input' || template === 'number' || template === 'select' || !!col.editorType;
}

export function columnSupportsFilter(col) {
  if (!col) return false;
  if (col.selection?.storage === 'collection') return false;
  if (col.filterable === false || col.Filterable === false) return false;
  const kind = resolveColumnKind(col);
  return kind !== 'seq' && kind !== 'actions';
}

export function isColumnSortable(col) {
  if (!col) return false;
  const kind = resolveColumnKind(col);
  if (kind === 'seq' || kind === 'actions' || kind === 'image') return false;
  if (col.sortable === false || col.Sortable === false || col.isSortable === false || col.IsSortable === false) return false;
  if (col.sortable === true || col.Sortable === true || col.isSortable === true || col.IsSortable === true) return true;
  if (col.sortable != null) return !!col.sortable;
  if (col.isSortable != null) return col.isSortable !== false;
  return true;
}

export function setRowFieldValue(row, propName, val) {
  if (!row || !propName) return;
  const camel = propName.charAt(0).toLowerCase() + propName.slice(1);
  const pascal = propName.charAt(0).toUpperCase() + propName.slice(1);
  row[propName] = val;
  if (camel !== propName) row[camel] = val;
  if (pascal !== propName) row[pascal] = val;
}

function isBoolEditor(col) {
  const editor = col?.editorType || col?.EditorType || '';
  return editor === 'Bool' || editor === 'Checkbox' || editor === 'Switch';
}

function propNameOf(col) {
  return col?.propertyName || col?.PropertyName || col?.field || col?.Field || '';
}

/**
 * 收集视图里声明的 Selection 回填映射，返回「目标列 → 来源字段」。
 * 视图用 .Set(子表列, 目录行字段) 声明（存为 selection.fillMappings），
 * 列名和目录字段名对不上时（如子表 UserEnabled 对 SysUser.IsEnabled）靠它对齐，
 * 不用在每个命令里再抄一份映射。
 */
export function collectSelectionAliases(...propertyLists) {
  const aliases = new Map();
  for (const list of propertyLists) {
    for (const prop of list || []) {
      for (const {source: sourceProp, target: targetProp} of prop?.selection?.fillMappings || []) {
        if (!sourceProp || typeof targetProp !== 'string' || !targetProp) continue;
        if (sourceProp === targetProp) continue;
        aliases.set(targetProp.toLowerCase(), sourceProp);
      }
    }
  }
  return aliases;
}

/**
 * 按列定义建一条新行。所有写入走 setRowFieldValue，两种大小写各一份，
 * 和 fetchData 归一化后的行、单元格编辑写回的行保持同一形状；
 * 否则 vxe insertAt 会把缺的列键补成 null。
 *
 * 每列取值顺序：来源行同名字段 → 视图声明的回填别名 → 列上声明的默认值 → 布尔列补 false。
 *
 * @param {Array} columns 列或属性元数据（listProperties / 已 normalize 的列）
 * @param {{ source?: object, keyField?: string, keyValue?: any, extraFields?: object, aliases?: Map<string,string> }} opts
 */
export function buildRow(columns, opts = {}) {
  const { source = null, keyField = '', keyValue, extraFields = null, aliases = null } = opts;
  const row = { isNew: true };
  const keyLower = keyField ? keyField.toLowerCase() : '';

  for (const col of columns || []) {
    const name = propNameOf(col);
    if (!name) continue;
    const lower = name.toLowerCase();
    if (lower === 'id' || (keyLower && lower === keyLower)) continue;

    let val;
    if (source) {
      val = pickField(source, name);
      const alias = aliases?.get(lower);
      if (val === undefined && alias) val = pickField(source, alias);
    }
    if (val !== undefined) {
      setRowFieldValue(row, name, val);
      continue;
    }

    const hasDefault = col.hasDefaultValue ?? col.HasDefaultValue;
    const defaultVal = col.defaultValue ?? col.DefaultValue;
    if (hasDefault && defaultVal !== undefined) setRowFieldValue(row, name, defaultVal);
    else if (isBoolEditor(col)) setRowFieldValue(row, name, false);
  }

  if (keyField && keyValue !== undefined) setRowFieldValue(row, keyField, keyValue);
  for (const [field, val] of Object.entries(extraFields || {})) {
    setRowFieldValue(row, field, val);
  }
  return row;
}

export function isCellReadonly(col, row) {
  if (!col) return false;
  const ctx = { isNew: !!(row?.isNew || row?._isNew || (!row?.id && !row?.Id)) };
  const data = { ...(row || {}), isNew: ctx.isNew };
  if (window.AclUiRules) {
    return window.AclUiRules.isReadonly(col, data, ctx);
  }
  if (col.isReadonly || col.IsReadonly || col.readonly) return true;
  if (ctx.isNew) {
    return !!(col.isReadonlyOnInsert || col.IsReadonlyOnInsert);
  }
  return !!(col.isReadonlyOnUpdate || col.IsReadonlyOnUpdate);
}

export function getDropdownCellValue(row, col, dictCache = {}) {
  if (!row || !col) return '';
  const raw = getRowValue(row, col.propertyName);
  if (raw === null || raw === undefined || raw === '') return '';
  const opts = getEnumOptions(col, dictCache);
  const rawStr = String(raw).trim();
  const rawLower = rawStr.toLowerCase();
  const matched = opts.find(o => {
    const oValStr = String(o.value !== undefined ? o.value : '').trim();
    const oKeyStr = String(o.key || o.name || '').trim().toLowerCase();
    const oLabelStr = String(o.label || '').trim().toLowerCase();
    return oValStr === rawStr || oKeyStr === rawLower || oLabelStr === rawLower;
  });

  return matched && matched.value !== undefined ? String(matched.value) : String(raw);
}

export function getSplitValues(val) {
  if (val === null || val === undefined || val === '') return [];
  if (Array.isArray(val)) return val;
  return String(val).split(',').map(s => s.trim()).filter(Boolean);
}

/** 超过 JS 安全整数的雪花 ID 保持字符串，禁止 Number()/parseInt。 */
export function coerceIfSafeNumber(val) {
  if (val == null || val === '' || typeof val === 'boolean') return val;
  const s = String(val).trim();
  if (!/^-?\d+(\.\d+)?$/.test(s)) return val;
  const digits = s.replace(/^-/, '').split('.')[0];
  if (digits.length > 15) return s;
  const n = Number(s);
  return Number.isNaN(n) ? val : n;
}

export function canCompareAsNumber(val) {
  if (val == null || val === '' || typeof val === 'boolean') return false;
  const s = String(val).trim();
  if (!/^-?\d+(\.\d+)?$/.test(s)) return false;
  return s.replace(/^-/, '').split('.')[0].length <= 15;
}


/** Read the public table's filter values, including the fallback event payload. */
export function readColumnFilters(table, params = {}) {
  let checked=table?.getCheckedFilters?.() || [];
  if(!checked.length && Array.isArray(params.filterList))checked=params.filterList;
  const filters={};
  for(const item of checked){const values=item.datas?.[0]?.vals || item.values || [];if(item.field && values.length)filters[item.field]=values.map(value=>value==null?'':String(value));}
  return filters;
}
