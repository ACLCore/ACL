/**
 * 用户管理「解锁」：清除密码连续输错导致的锁定与失败计数。
 */
function resolveRow(context) {
  if (context.currentRow) return context.currentRow;
  if (context.selectedRows && context.selectedRows.length > 0) return context.selectedRows[0];
  return null;
}

export function canExecute(context) {
  return !!resolveRow(context);
}

export async function execute(context) {
  const row = resolveRow(context);
  const rawId = row && (row.id ?? row.Id);
  if (rawId == null || String(rawId).trim() === '' || String(rawId) === '0') {
    context.$toast?.warning('请先选择要解锁的用户。');
    return;
  }

  const who = row.userCode || row.UserCode || '';
  let confirmed = true;
  if (window.HostUI && typeof window.HostUI.confirmAsync === 'function') {
    confirmed = await window.HostUI.confirmAsync('解锁确认', `确定解锁用户 ${who} 吗？将清除其锁定状态与密码错误次数。`);
  }
  if (!confirmed) return;

  // 雪花 Id 保持字符串，不转 Number
  await context.executeHandler({ userId: String(rawId) });
  context.$toast?.success(`已解锁 ${who}`);
  if (typeof context.refresh === 'function') await context.refresh();
}
