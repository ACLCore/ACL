/**
 * 扫描识别模块：POST /api/module-manager/scan
 */
export function canExecute() {
    return true;
}

export async function execute(context) {
    const { refresh, $toast } = context;
    let body = null;
    try {
        const res = await fetch('/api/module-manager/scan', { method: 'POST' });
        body = await res.json().catch(() => null);
    } catch (e) {
        $toast?.error('网络请求异常');
        return;
    }
    if (body?.isSuccess === true) {
        $toast?.success('模块目录扫描同步成功');
        if (typeof refresh === 'function') refresh(true);
        return;
    }
    const err = body?.error || {};
    const parts = [err.message || '模块扫描失败'];
    if (err.code) parts.push(`错误码 ${err.code}`);
    if (err.traceId) parts.push(`追踪号 ${err.traceId}`);
    $toast?.error(parts.join('，'));
}
