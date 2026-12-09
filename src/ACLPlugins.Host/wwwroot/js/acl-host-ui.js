/**
 * 插件前端（Vue / React）统一的 Host UI 封装。
 * 依赖 hostui-bridge.js 已初始化 window.HostUI。
 */
(function (global) {
    function ensureHostUi() {
        if (!global.HostUI) {
            throw new Error('HostUI Bridge 未初始化，请确认页面已加载 HostUIBridge。');
        }
        return global.HostUI;
    }

    function createApi() {
        const host = () => ensureHostUi();
        return {
            toast: {
                success: (msg) => host().showSuccess(msg),
                error: (msg) => host().showError(msg),
                warning: (msg) => host().showWarning(msg),
                info: (msg) => host().showInfo(msg)
            },
            message: {
                success: (msg) => host().showMessageBar(msg, 'success'),
                error: (msg) => host().showMessageBar(msg, 'error'),
                warning: (msg) => host().showMessageBar(msg, 'warning'),
                info: (msg) => host().showMessageBar(msg, 'info')
            },
            messageBox: {
                success: async (title, msg) => host().showMessageBoxAsync(msg, title, 'success'),
                error: async (title, msg) => host().showMessageBoxAsync(msg, title, 'error'),
                warning: async (title, msg) => host().showMessageBoxAsync(msg, title, 'warning'),
                info: async (title, msg) => host().showMessageBoxAsync(msg, title, 'info')
            },
            dialog: {
                confirm: async (title, msg) => host().confirmAsync(title, msg),
                alert: async (title, msg) => host().showMessageAsync(msg, title)
            },
            command: async (commandName, payload) => host().executeCommand(commandName, payload),
            dispatchCommand: (commandName, payload) => host().dispatchCommand(commandName, payload),
            importDialog: (entityName, options) => global.aclOpenImportModal(entityName, options),
            navigateTo: (url) => host().navigateTo(url),
            openTab: (url, title) => host().openTab(url, title),
            raw: () => host()
        };
    }

    function canAction(props, key) {
        const actions = props && props.actions;
        return Array.isArray(actions) && actions.indexOf(key) !== -1;
    }

    const i18nCatalogs = {};
    const i18nInflight = {};
    let currentPluginKey = '';

    function getCurrentLang() {
        if (typeof document !== 'undefined' && document.documentElement && document.documentElement.lang) {
            return document.documentElement.lang;
        }
        return 'zh-CN';
    }

    function formatPlaceholders(template, args) {
        if (!args || args.length === 0 || typeof template !== 'string') {
            return template;
        }
        return template.replace(/\{(\d+)\}/g, function (match, index) {
            const idx = parseInt(index, 10);
            return idx >= 0 && idx < args.length && args[idx] !== undefined && args[idx] !== null
                ? String(args[idx])
                : match;
        });
    }

    function setCatalog(lang, plugin, entries) {
        const key = (lang || 'zh-CN') + '|' + (plugin || '');
        i18nCatalogs[key] = entries && typeof entries === 'object' ? entries : {};
    }

    async function loadCatalog(plugin) {
        const lang = getCurrentLang();
        const normPlugin = plugin || '';
        currentPluginKey = normPlugin;
        if (!lang || lang.toLowerCase() === 'zh-cn') {
            return {};
        }

        const cacheKey = lang + '|' + normPlugin;
        if (i18nCatalogs[cacheKey]) {
            return i18nCatalogs[cacheKey];
        }
        if (i18nInflight[cacheKey]) {
            return i18nInflight[cacheKey];
        }

        const url = '/api/i18n/catalog' + (normPlugin ? ('?plugin=' + encodeURIComponent(normPlugin)) : '');
        i18nInflight[cacheKey] = (async function () {
            try {
                const res = await fetch(url, { credentials: 'same-origin' });
                if (!res.ok) return {};
                const payload = await res.json();
                const dict = (payload && payload.data) || {};
                i18nCatalogs[cacheKey] = dict;
                if (!normPlugin) {
                    i18nCatalogs[lang + '|'] = dict;
                }
                return dict;
            } catch (_) {
                return {};
            } finally {
                delete i18nInflight[cacheKey];
            }
        })();

        return i18nInflight[cacheKey];
    }

    function t(key) {
        if (key === undefined || key === null) return '';
        const strKey = String(key);
        const args = Array.prototype.slice.call(arguments, 1);
        const lang = getCurrentLang();
        if (!lang || lang.toLowerCase() === 'zh-cn') {
            return formatPlaceholders(strKey, args);
        }

        const scopedDict = currentPluginKey ? i18nCatalogs[lang + '|' + currentPluginKey] : null;
        const globalDict = i18nCatalogs[lang + '|'];
        const template = (scopedDict && scopedDict[strKey] !== undefined)
            ? scopedDict[strKey]
            : (globalDict && globalDict[strKey] !== undefined ? globalDict[strKey] : strKey);
        return formatPlaceholders(template, args);
    }

    global.AclI18n = {
        t: t,
        loadCatalog: loadCatalog,
        setCatalog: setCatalog,
        getLang: getCurrentLang
    };

    function injectVueApp(app, props) {
        const api = createApi();
        app.config.globalProperties.$toast = api.toast;
        app.config.globalProperties.$message = api.message;
        app.config.globalProperties.$messageBox = api.messageBox;
        app.config.globalProperties.$dialog = api.dialog;
        app.config.globalProperties.$command = api.command;
        app.config.globalProperties.$dispatchCommand = api.dispatchCommand;
        app.config.globalProperties.$importDialog = api.importDialog;
        app.config.globalProperties.$can = (key) => canAction(props, key);
        app.config.globalProperties.$host = api;
        app.config.globalProperties.t = global.AclI18n.t;
        app.config.globalProperties.$t = global.AclI18n.t;
        if (typeof app.provide === 'function') {
            app.provide('t', global.AclI18n.t);
        }
        return api;
    }

  /** React 组件 props：与 Vue 的 $toast / $command 命名对齐 */
    function getHostProps(initialProps) {
        const api = createApi();
        const base = initialProps && typeof initialProps === 'object' ? { ...initialProps } : {};
        if (typeof initialProps === 'string') {
            base.entityName = initialProps;
        }
        return {
            ...base,
            host: api,
            $toast: api.toast,
            $message: api.message,
            $messageBox: api.messageBox,
            $dialog: api.dialog,
            $command: api.command,
            $dispatchCommand: api.dispatchCommand,
            $importDialog: api.importDialog,
            $can: (key) => canAction(base, key)
        };
    }

    function dispatchEntityTableRefresh() {
        document.dispatchEvent(new CustomEvent('acl:refresh-entity-table'));
    }

    global.AclHostUi = {
        createApi,
        injectVueApp,
        getHostProps,
        dispatchEntityTableRefresh
    };

    function apiErrorText(parsed, fallback) {
        return window.AclApi.errorText(parsed, fallback);
    }

    /**
     * 解析网关 JSON：失败时抛出 errorMessage，成功则返回原始文本供 Blazor 继续解析。
     */
    async function readGatewayJson(resp) {
        const text = await resp.text();
        let parsed;
        try {
            parsed = JSON.parse(text);
        } catch {
            throw new Error(text || ('HTTP ' + resp.status));
        }
        if (parsed.isSuccess !== true && parsed.IsSuccess !== true) {
            throw new Error(apiErrorText(parsed, 'HTTP ' + resp.status));
        }
        return text;
    }

    async function saveResponseBlob(resp, fileName) {
        const contentType = (resp.headers.get('content-type') || '').toLowerCase();
        if (!resp.ok || contentType.includes('application/json')) {
            let message = '下载失败: HTTP ' + resp.status;
            try {
                const parsed = JSON.parse(await resp.text());
                message = apiErrorText(parsed, message);
            } catch { /* keep default */ }
            throw new Error(message);
        }

        const blob = await resp.blob();
        const a = document.createElement('a');
        a.href = URL.createObjectURL(blob);
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(a.href);
    }

    /**
     * 下载导入模板（失败时抛出网关 errorMessage，不使用 eval）。
     */
    global.aclDownloadImportTemplate = async function (entityName, fileName) {
        const resp = await fetch(`/api/data/${encodeURIComponent(entityName)}/import-template`, {
            credentials: 'include'
        });
        await saveResponseBlob(resp, fileName);
    };

    /**
     * 导出导入失败行。failedRowsJson 为已序列化的失败行数组。
     */
    global.aclExportFailedRows = async function (entityName, failedRowsJson, fileName) {
        const failedRows = JSON.parse(failedRowsJson || '[]');
        const resp = await fetch(`/api/data/${encodeURIComponent(entityName)}/export-failed`, {
            method: 'POST',
            credentials: 'include',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ failedRows })
        });
        await saveResponseBlob(resp, fileName);
    };

    /**
     * 初始化表格列宽拖拽调整手柄
     * @param {HTMLElement|string} target
     */
    global.aclInitColumnResizer = function (target) {
        const el = typeof target === 'string' ? document.querySelector(target) : target;
        if (!el) return;
        const table = el.tagName === 'TABLE' ? el : el.querySelector('table');
        if (!table) return;

        const ths = table.querySelectorAll('th');
        ths.forEach(th => {
            if (th.querySelector('.col-resizer')) return;
            const resizer = document.createElement('span');
            resizer.className = 'col-resizer';
            th.appendChild(resizer);

            resizer.addEventListener('mousedown', function (e) {
                e.preventDefault();
                e.stopPropagation();
                const startX = e.pageX;
                const startWidth = th.offsetWidth;

                function onMouseMove(moveEvent) {
                    const newWidth = Math.max(40, startWidth + (moveEvent.pageX - startX));
                    th.style.width = newWidth + 'px';
                    th.style.minWidth = newWidth + 'px';
                }

                function onMouseUp() {
                    document.removeEventListener('mousemove', onMouseMove);
                    document.removeEventListener('mouseup', onMouseUp);
                }

                document.addEventListener('mousemove', onMouseMove);
                document.addEventListener('mouseup', onMouseUp);
            });
        });
    };
})(window);
