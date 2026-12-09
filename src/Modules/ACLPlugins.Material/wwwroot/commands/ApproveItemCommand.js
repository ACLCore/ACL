import { openComponentDialog } from '/_content/ACLPlugins.Core/vue-components/helpers/aclDialogHost.js';

/**
 * 决定工具栏「审核(弹窗)」按钮是否可用
 */
export function canExecute(context) {
  const hasChecked = context.selectedRows && context.selectedRows.length > 0;
  const hasCurrent = !!(context.currentRow || (context.selectedRowId != null && context.selectedRowId !== ''));
  return hasChecked || hasCurrent;
}

/**
 * 执行「审核(弹窗)」操作：通过 JS 打开专属审核弹窗，展示编码和名称并录入审核意见
 */
export async function execute(context) {
  const target = (context.selectedRows && context.selectedRows[0]) || context.currentRow;
  const id = target?.id ?? target?.Id ?? context.selectedRowId;

  if (id == null || String(id).trim() === '' || String(id) === '0') {
    context.$toast?.warning('请先在列表中选中要审核的物料！');
    return;
  }

  const itemCode = target?.code ?? target?.Code ?? '';
  const itemName = target?.name ?? target?.Name ?? '';

  // 🌟 打开 JS 审核弹窗组件
  await openComponentDialog(
    '/_content/ACLPlugins.Material/dialogs/MaterialAuditDialog.vue',
    {
      itemCode,
      itemName,
      onConfirmed: async ({ decision, opinion }) => {
        try {
          await context.executeHandler([String(id)]);
          if (decision === 'reject') {
            context.$toast?.info(`物料【${itemCode}】已标记驳回处理`);
          }
        } catch (err) {
          context.$toast?.error(err.message || '审核处理失败');
        }
      }
    },
    context
  );
}
