import { loadCompleteCollection } from '../../helpers/loadCompleteCollection.js';
import { entityIdEq } from './viewPageMode.js';

/** Entity page transport. PageListView owns presentation and pending changes. */
export async function loadEntityRows({ entity, viewCode, filter, orderBy, pageIndex, pageSize }) {
  const params = new URLSearchParams({ pageIndex, pageSize });
  if (filter) params.set('filter', filter);
  if (orderBy) params.set('orderBy', orderBy);
  if (viewCode) params.set('viewCode', viewCode);
  const response = await fetch(`/api/data/${encodeURIComponent(entity)}/list?${params}`);
  const api = await window.AclApi.readApi(response);
  if (!api.ok) throw new Error(api.message || `数据加载失败 (${response.status})`);
  const data = api.data;
  if (Array.isArray(data)) return { items: data, total: data.length };
  if (!data || !Array.isArray(data.items ?? data.Items)) throw new Error('列表接口必须返回 items 和 total');
  return { items: data.items ?? data.Items, total: data.total ?? data.Total, totalCapped: (data.totalCapped ?? data.TotalCapped) === true,
    pageIndex: data.pageIndex ?? data.PageIndex, pageSize: data.pageSize ?? data.PageSize };
}

export async function loadEntityChildRows({child, parentId, parentEntity}) {
  const entity = child.childEntityName || child.ChildEntityName;
  const filter = entityIdEq(child.parentField || child.ParentField || (parentEntity + 'Id'), parentId);
  const viewCode = child.viewCode || child.ViewCode || entity;
  if (!entity || !filter) throw new Error('子集合缺少实体或父记录信息');
  return loadCompleteCollection(async (page, pageSize) => {
    const params = new URLSearchParams({filter, pageIndex:String(page), pageSize:String(pageSize)});
    if (viewCode !== entity) params.set('viewCode', viewCode);
    const response = await fetch(`/api/data/${encodeURIComponent(entity)}/list?${params}`);
    if (!window.AclApi?.readPagedApi) throw new Error('分页响应读取器未初始化');
    return window.AclApi.readPagedApi(response);
  }, {pageSize:200, maxPages:20});
}

export async function saveEntityChanges(changes) {
  return window.HostUI.executeCommand('EntityCrud', changes);
}

/** Entity filter-tree metadata -> the generic list's flat tree nodes. */
export async function loadEntityFilterRows(meta) {
  const entity = meta.entityName || meta.EntityName;
  const parentField = meta.parentField || meta.ParentField;
  const labelField = meta.labelField || meta.LabelField;
  const valueField = meta.valueField || meta.ValueField;
  const root = String(meta.rootParentValue ?? meta.RootParentValue ?? '');
  if (!entity || !parentField || !labelField || !valueField || !root)
    throw new Error('实体筛选树必须声明实体、主键、父键、名称和根节点');
  const { items } = await loadEntityRows({ entity, pageIndex: 1, pageSize: 5000,
    filter: (meta.enabledOnly ?? meta.EnabledOnly) === false ? '' : 'isEnabled eq true' });
  const pick = (row, name) => row[name] ?? row[name[0].toLowerCase() + name.slice(1)] ?? row[name[0].toUpperCase() + name.slice(1)];
  const byParent = new Map();
  for (const row of items) {
    const node = { id: String(pick(row, valueField) ?? ''), parentId: String(pick(row, parentField) ?? '0'),
      label: String(pick(row, labelField) ?? ''), code: pick(row, 'Code') || '', disabled: pick(row, 'IsEnabled') === false };
    if (!byParent.has(node.parentId)) byParent.set(node.parentId, []);
    byParent.get(node.parentId).push(node);
  }
  const nodes = [], visited = new Set();
  function walk(parent, depth) {
    for (const node of (byParent.get(parent) || []).sort((a, b) => a.label.localeCompare(b.label, 'zh'))) {
      if (visited.has(node.id)) throw new Error('实体筛选树含有重复或循环节点');
      visited.add(node.id);
      nodes.push({ ...node, depth });
      walk(node.id, depth + 1);
    }
  }
  walk(root, 0);
  return nodes;
}

/** 优先 filename*（UTF-8 页面名），否则 filename。 */
export function fileNameFromDisposition(disposition) {
  if (!disposition) return '';
  const star = /filename\*\s*=\s*(?:UTF-8''|utf-8'')?([^;\n]+)/i.exec(disposition);
  if (star) {
    try { return decodeURIComponent(star[1].trim().replace(/^["']|["']$/g, '')); } catch { /* 继续用 filename */ }
  }
  const plain = /filename\s*=\s*((['"]).*?\2|[^;\n]*)/i.exec(disposition);
  if (!plain) return '';
  try { return decodeURIComponent(plain[1].replace(/['"]/g, '').trim()); } catch { return plain[1].replace(/['"]/g, '').trim(); }
}

/** signal 中止时服务端随请求一起停止取数和生成文件。 */
export async function exportEntityRows(request) {
  const { viewCode, signal, ...body } = request;
  const query = viewCode ? `?viewCode=${encodeURIComponent(viewCode)}` : '';
  const response = await fetch(`/api/data/${encodeURIComponent(request.entityName)}/export${query}`, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body), signal
  });
  const contentType = (response.headers.get('Content-Type') || '').toLowerCase();
  if (!response.ok || contentType.includes('application/json')) {
    const api = await window.AclApi.readApi(response);
    throw new Error(api.message || `导出失败 (${response.status})`);
  }
  const fileName = fileNameFromDisposition(response.headers.get('Content-Disposition'))
    || `${request.entityName}_${(window.AclI18n && window.AclI18n.t) ? window.AclI18n.t('数据导出') : '数据导出'}.xlsx`;
  return { blob: await response.blob(), fileName };
}

/** Read only a declared selection field of a visible parent; no independent child page grant is needed. */
export async function loadEntitySelectionRows({entity, viewCode, row, field, signal}) {
  const id = row.id ?? row.Id;
  if (id == null || String(id) === '0') throw new Error('父记录尚未保存');
  const params = new URLSearchParams();
  if (viewCode) params.set('viewCode', viewCode);
  const response = await fetch(`/api/data/${encodeURIComponent(entity)}/${encodeURIComponent(id)}/fields/${encodeURIComponent(field)}?${params}`, { signal });
  const api = await window.AclApi.readApi(response);
  if (!api.ok) throw new Error(api.message || '选择字段读取失败');
  if (api.data?.complete !== true || !Array.isArray(api.data.rows)) throw new Error('选择字段没有完整加载');
  return api.data.rows;
}
