/**
 * 组成员页签「设为组主」。只对已保存进组的人操作；未保存的暂存行不点亮按钮。
 */
function isSnowflake(value) {
  return /^\d{15,}$/.test(String(value ?? ''));
}

function isUnsaved(row) {
  if (!row) return true;
  if (row.isNew || row._isNew) return true;
  return !isSnowflake(row.id ?? row.Id);
}

function isOwner(row) {
  const type = row?.memberType ?? row?.MemberType;
  return type === 1 || type === '1' || String(type ?? '').toLowerCase() === 'owner';
}

function collectRows(context) {
  const checked = context?.selectedRows || [];
  if (checked.length > 0) return checked;
  return context?.currentRow ? [context.currentRow] : [];
}

function resolvePayload(context) {
  const rows = collectRows(context);
  const groupId = String(
    context?.parentId ?? rows[0]?.groupId ?? rows[0]?.GroupId ?? '');
  const userIds = [...new Set(rows
    .map(r => String(r.userId ?? r.UserId ?? ''))
    .filter(isSnowflake))];
  return { rows, groupId: isSnowflake(groupId) ? groupId : '', userIds };
}

export function canExecute(context) {
  const p = resolvePayload(context);
  if (p.groupId === '' || p.rows.length === 0) return false;
  if (p.rows.some(isUnsaved)) return false;
  if (p.rows.some(isOwner)) return false;
  return p.userIds.length > 0;
}

export async function execute(context) {
  const payload = resolvePayload(context);
  if (payload.groupId === '' || payload.userIds.length === 0) {
    context.$toast?.warning('请先选择组员。');
    return;
  }
  if (payload.rows.some(isUnsaved)) {
    context.$toast?.warning('请先保存组员，再设为组长。');
    return;
  }

  let confirmed = true;
  if (window.HostUI && typeof window.HostUI.confirmAsync === 'function') {
    confirmed = await window.HostUI.confirmAsync(
      '设为组长',
      `确定把选中的 ${payload.userIds.length} 人设为组长吗？组长可以自助加入或移出这个组的组员。`);
  }
  if (!confirmed) return;

  await context.executeHandler({ groupId: payload.groupId, userIds: payload.userIds });
}
