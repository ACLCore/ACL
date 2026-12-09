/**
 * 按当前规则的编码段拼接预览，例如 xx + 年 + 流水 → xx20260001。
 */
export function canExecute(context) {
    return !!(context.currentRow || (context.selectedRows && context.selectedRows.length));
}

export async function execute(context) {
    const row = context.currentRow || (context.selectedRows && context.selectedRows[0]);
    const ruleCode = row && (row.code || row.Code);
    if (!ruleCode) {
        context.$toast?.warning('请先选中一条编码规则');
        return;
    }
    try {
        const res = await fetch(`/api/CodeRule/preview?ruleCode=${encodeURIComponent(ruleCode)}`);
        const api = window.AclApi ? await window.AclApi.readApi(res) : { ok: res.ok, data: await res.json().then(j => j.data ?? j).catch(() => null) };
        if (!api.ok || !api.data) {
            context.$toast?.error((api.message || api.data?.message) || '预览失败');
            return;
        }
        context.$toast?.success(`预览：${api.data}`);
    } catch (e) {
        context.$toast?.error('预览请求失败');
    }
}
