/** 分配权限针对父角色；权限行的 ID 不能作为角色 ID。 */
function roleId(context) {
    if (String(context?.parentField ?? '').toLowerCase() !== 'roleid') return null;
    const id = String(context?.parentId ?? '');
    return /^[1-9][0-9]*$/.test(id) ? id : null;
}

export function canExecute(context) {
    return roleId(context) !== null;
}

export async function execute(context) {
    const id = roleId(context);
    if (!id) {
        context?.$toast?.warning('请先选择已保存的角色');
        return;
    }
    if (!window.HostUI?.dispatchCommand) {
        context?.$toast?.error('Host UI 桥接未就绪，请刷新页面后重试');
        return;
    }
    // 后端从角色记录取得名称；成功后通过 HostUI 广播刷新列表。
    await window.HostUI.dispatchCommand('GrantPermissions', { roleId: id });
}
