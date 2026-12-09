export function canExecute(context) {
    return !!(context?.selectedRowId || context?.currentRow?.id || context?.currentRow?.Id);
}

export async function execute(context) {
    const id = context.selectedRowId
        || context.currentRow?.id
        || context.currentRow?.Id;
    if (!id) {
        context.$toast?.error('请先选择一条附件');
        return;
    }
    window.open(`/api/attachments/file/${id}`, '_blank', 'noopener');
}
