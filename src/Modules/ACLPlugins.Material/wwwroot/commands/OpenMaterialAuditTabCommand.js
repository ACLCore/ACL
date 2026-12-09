/**
 * 打开物料审核单据 Tab 前端命令模块
 */

export function canExecute(context) {
  const hasChecked = context.selectedRows && context.selectedRows.length > 0;
  const hasCurrent = !!(context.currentRow || (context.selectedRowId != null && context.selectedRowId !== ''));
  return hasChecked || hasCurrent;
}

export async function execute(context) {
  let ids = (context.selectedRows || []).map(r => r.id ?? r.Id);
  if (ids.length === 0 && context.currentRow) {
    const cid = context.currentRow.id ?? context.currentRow.Id;
    if (cid) ids = [cid];
  }
  if (ids.length === 0 && context.selectedRowId) {
    ids = [context.selectedRowId];
  }

  if (ids.length === 0) {
    context.$toast?.warning('请先在列表中选中要查看审核单据的物料行！');
    return;
  }

  // 呼叫后端 Handler，后端返回 CommandResult.Open 自动在新 Tab 打开 MaterialAuditRecord
  await context.executeHandler(ids.map(id => String(id)));
}
