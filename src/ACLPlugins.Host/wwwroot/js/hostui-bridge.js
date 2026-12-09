async function executeCommandHttp(commandName, payload) {
    const res = await fetch('/api/command/execute', {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
            commandName,
            payload: payload ?? {}
        })
    });

    const parsed = window.AclApi
        ? await window.AclApi.readApi(res)
        : { ok: res.ok, data: await res.json().catch(() => null), message: res.statusText };

    if (!parsed.ok) {
        const err = new Error(parsed.message || '命令执行失败');
        err.data = parsed.data ?? parsed.errors;
        throw err;
    }
    return parsed.data;
}

window.initHostUIBridge = (dotNetHelper) => {
    window.HostUI = {
        showSuccess: (message) => dotNetHelper.invokeMethodAsync('ShowSuccess', message),
        showError: (message) => dotNetHelper.invokeMethodAsync('ShowError', message),
        showWarning: (message) => dotNetHelper.invokeMethodAsync('ShowWarning', message),
        showInfo: (message) => dotNetHelper.invokeMethodAsync('ShowInfo', message),
        confirmAsync: async (title, message) => await dotNetHelper.invokeMethodAsync('ConfirmAsync', title, message),
        showMessageAsync: async (message, title) => await dotNetHelper.invokeMethodAsync('ShowMessageAsync', message, title),
        showMessageBoxAsync: async (message, title, intent) => await dotNetHelper.invokeMethodAsync('ShowMessageBoxAsync', message, title, intent),
        showMessageBar: (message, intent) => dotNetHelper.invokeMethodAsync('ShowMessageBar', message, intent),

        navigateTo: (url) => dotNetHelper.invokeMethodAsync('NavigateTo', url),
        openTab: (url, title) => {
            if (window.parent && window.parent !== window && typeof window.parent.openTab === 'function') {
                window.parent.openTab(url, title);
            } else {
                dotNetHelper.invokeMethodAsync('OpenTab', url, title || '');
            }
        },

        executeCommand: (commandName, payload) => executeCommandHttp(commandName, payload),

        dispatchCommand: (commandName, payload) => {
            const promise = dotNetHelper.invokeMethodAsync('DispatchCommand', commandName, JSON.stringify(payload ?? {}));
            promise.catch((err) => {
                const msg = err?.message || String(err);
                if (window.HostUI?.showError) {
                    window.HostUI.showError('命令调度失败: ' + msg);
                } else {
                    console.error('[HostUI] dispatchCommand failed:', err);
                }
            });
        },

        refreshEntityTable: () => {
            document.dispatchEvent(new CustomEvent('acl:refresh-entity-table'));
        }
    };
};

window.AclStorageKeys = {
    AccessToken: 'acl_access_token',
    UserName: 'acl_user_name',
    CurrentOrgId: 'acl_current_org_id',
    CurrentEnterpriseId: 'acl_current_enterprise_id',
    CurrentOrgName: 'acl_current_org_name',
    CurrentScopeNode: 'acl_current_scope_node',
    CurrentScopeNodeName: 'acl_current_scope_node_name',
    CurrentScopeNodeType: 'acl_current_scope_node_type',
    OrgIds: 'acl_org_ids',
    OpenTabs: 'acl_open_tabs'
};

window.AclSession = {
    async setAccessTokenCookie(token) {
        if (!token) return false;
        const res = await fetch('/api/auth/session-cookie', {
            method: 'POST',
            credentials: 'include',
            headers: {
                Authorization: 'Bearer ' + token
            }
        });
        const json = await res.json().catch(() => null);
        const success = !!(res.ok && json && (json.isSuccess ?? json.success));
        if (success) window.dispatchEvent(new Event('acl:session-changed'));
        return success;
    },
    clearStationChoices() {
        const prefix = 'acl_station_';
        const drop = [];
        for (let i = 0; i < localStorage.length; i++) {
            const key = localStorage.key(i);
            if (key && key.indexOf(prefix) === 0) drop.push(key);
        }
        drop.forEach(key => localStorage.removeItem(key));
    },
    async clearAccessTokenCookie() {
        window.AclSession.clearStationChoices();
        await fetch('/api/auth/logout', { method: 'POST', credentials: 'include' });
        window.dispatchEvent(new Event('acl:session-changed'));
    },
    async currentUser() {
        const res = await fetch('/api/auth/current-user');
        const json = await res.json();
        return json && json.isSuccess ? json.data : null;
    },
    async switchOrg(orgId, nodeCode) {
        let url = '/api/auth/switch-org?targetOrgId=' + encodeURIComponent(orgId);
        if (nodeCode) url += '&targetNodeCode=' + encodeURIComponent(nodeCode);
        const res = await fetch(url, { method: 'POST' });
        const json = await res.json();
        if (!json || !json.isSuccess) {
            const msg = json?.error?.message || json?.message || '切换组织失败';
            throw new Error(msg);
        }
        const data = json.data || {};
        const tokenKey = window.AclStorageKeys.AccessToken;
        const currentOrgKey = window.AclStorageKeys.CurrentOrgId;
        if (data.accessToken) {
            localStorage.setItem(tokenKey, data.accessToken);
            await window.AclSession.setAccessTokenCookie(data.accessToken);
        }
        if (data.token) {
            localStorage.setItem(tokenKey, data.token);
            await window.AclSession.setAccessTokenCookie(data.token);
        }
        if (data.currentOrgId) localStorage.setItem(currentOrgKey, data.currentOrgId);
        const enterpriseKey = window.AclStorageKeys.CurrentEnterpriseId;
        if (data.currentEnterpriseId) localStorage.setItem(enterpriseKey, data.currentEnterpriseId);
        else localStorage.removeItem(enterpriseKey);
        if (data.orgName) localStorage.setItem(window.AclStorageKeys.CurrentOrgName, data.orgName);
        const nodeKey = window.AclStorageKeys.CurrentScopeNode;
        const nodeNameKey = window.AclStorageKeys.CurrentScopeNodeName;
        const nodeTypeKey = window.AclStorageKeys.CurrentScopeNodeType;
        if (data.nodeCode) {
            localStorage.setItem(nodeKey, data.nodeCode);
            if (data.nodeName) localStorage.setItem(nodeNameKey, data.nodeName);
            else localStorage.removeItem(nodeNameKey);
            if (data.nodeType) localStorage.setItem(nodeTypeKey, data.nodeType);
            else localStorage.removeItem(nodeTypeKey);
        } else {
            localStorage.removeItem(nodeKey);
            localStorage.removeItem(nodeNameKey);
            localStorage.removeItem(nodeTypeKey);
        }
        window.dispatchEvent(new Event('acl:session-changed'));
        return data;
    }
};
