/**
 * 用户管理：打开“登录安全设置”（密码策略、登录失败锁定）。
 */
export async function execute() {
    const url = '/site-settings/PasswordPolicySettings';
    if (window.HostUI && typeof window.HostUI.openTab === 'function') {
        window.HostUI.openTab(url, '登录安全设置');
    } else if (window.HostUI && typeof window.HostUI.navigateTo === 'function') {
        window.HostUI.navigateTo(url);
    } else {
        window.location.href = url;
    }
}
