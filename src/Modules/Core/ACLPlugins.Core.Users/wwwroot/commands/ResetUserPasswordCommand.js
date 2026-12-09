/**
 * 用户管理「重置密码」：选中用户 → 弹窗输入新密码（可勾选“下次登录必须修改密码”）→ ResetUserPassword 命令。
 * 复杂度、历史等由后端按登录安全设置校验，前端只做非空与两次一致。
 */
import { openComponentDialog } from '/_content/ACLPlugins.Core/vue-components/helpers/aclDialogHost.js';

const dialogUrl = '/_content/ACLPlugins.Core.Users/dialogs/ResetUserPasswordDialog.vue';

function resolveRow(context) {
  if (context.currentRow) return context.currentRow;
  if (context.selectedRows && context.selectedRows.length > 0) return context.selectedRows[0];
  return null;
}

export function canExecute(context) {
  return !!resolveRow(context);
}

function askPassword(context, row) {
  return new Promise((resolve) => {
    let settled = false;
    const finish = (value) => {
      if (settled) return;
      settled = true;
      resolve(value);
    };
    openComponentDialog(dialogUrl, {
      userCode: row.userCode || row.UserCode || '',
      userName: row.userName || row.UserName || '',
      onConfirmed: (value) => finish(value),
      onRequestClose: () => finish(null)
    }, context).catch(() => finish(null));
  });
}

export async function execute(context) {
  const row = resolveRow(context);
  const rawId = row && (row.id ?? row.Id);
  if (rawId == null || String(rawId).trim() === '' || String(rawId) === '0') {
    context.$toast?.warning('请先选择要重置密码的用户。');
    return;
  }

  const input = await askPassword(context, row);
  if (!input) return;

  // 雪花 Id 保持字符串，不转 Number
  await context.executeHandler({
    userId: String(rawId),
    newPassword: input.newPassword,
    mustChangePassword: !!input.mustChangePassword
  });
  const who = row.userCode || row.UserCode || '';
  context.$toast?.success(input.mustChangePassword
    ? `已重置 ${who} 的密码，该用户下次登录须修改密码`
    : `已重置 ${who} 的密码`);
  if (typeof context.refresh === 'function') await context.refresh();
}
