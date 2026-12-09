/**
 * 单据页面业务配置：HTTP 拉数后走统一 AclDialog（openComponentDialog），不再开 Blazor Fluent 弹窗。
 */
import { openComponentDialog } from '/_content/ACLPlugins.Core/vue-components/helpers/aclDialogHost.js';

export function canExecute() {
    return true;
}

function unwrapCommand(res) {
    if (!res || typeof res !== 'object') return res;
    if (res.successStatus === false || res.SuccessStatus === false) {
        throw new Error(res.message || res.Message || '加载页面配置失败');
    }
    return res.data ?? res.Data ?? res;
}

export async function execute(context) {
    const view = context.view || {};
    const viewCode = context.viewCode || view.viewCode || view.ViewCode || '';
    const pageCode = context.pageCode
        || view.pageCode
        || view.PageCode
        || viewCode
        || context.entityName;

    if (!window.HostUI?.executeCommand) {
        context.$toast?.error('Host UI 桥接未就绪，请刷新页面后重试');
        return;
    }

    let model;
    try {
        const raw = context.executeHandler
            ? await context.executeHandler({
                action: 'load',
                pageCode,
                viewCode,
                entityName: context.entityName,
                domainName: context.domainName || ''
            })
            : unwrapCommand(await window.HostUI.executeCommand('PageConfigDrawer', {
                action: 'load',
                pageCode,
                viewCode,
                entityName: context.entityName,
                domainName: context.domainName || ''
            }));
        model = unwrapCommand(raw);
    } catch (err) {
        context.$toast?.error(err.message || '加载页面配置失败');
        return;
    }

    if (!model || !model.pageCode && !model.PageCode) {
        context.$toast?.error('未能加载页面配置');
        return;
    }

    await openComponentDialog(
        '/_content/ACLPlugins.Core.Foundation/dialogs/PageConfigDialog.vue',
        { model },
        context
    );
}
