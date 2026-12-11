/**
 * 插件 Vue / React 页面挂载器（ExtensionHost 容器调用）。
 */
(function (global) {
    const customElement = tag =>
        typeof tag === 'string' && (tag.startsWith('fluent-') || tag === 'iconify-icon');

    function normalizeInitialProps(initialProps) {
        if (typeof initialProps === 'string') return { entityName: initialProps };
        if (initialProps && typeof initialProps === 'object') return initialProps;
        return {};
    }

    function createVueLoaderOptions() {
        global.__aclVueModuleCache = global.__aclVueModuleCache || { vue: global.Vue };
        global.__aclVueModuleCache.vue = global.Vue;
        global.__aclVueCacheBust = global.__aclVueCacheBust || Date.now();
        return {
            moduleCache: global.__aclVueModuleCache,
            async getFile(url) {
                const cleanUrl = url.split('?')[0];
                let type;
                if (cleanUrl.endsWith('.vue')) type = '.vue';
                else if (cleanUrl.endsWith('.js') || cleanUrl.endsWith('.mjs')) type = '.mjs';
                else if (cleanUrl.endsWith('.css')) type = '.css';
                else if (cleanUrl.endsWith('.json')) type = '.json';

                const fetchUrl = url.includes('?') ? url : `${cleanUrl}?t=${global.__aclVueCacheBust}`;
                const res = await fetch(fetchUrl);
                return {
                    type,
                    getContentData: asBinary => (asBinary ? res.arrayBuffer() : res.text())
                };
            },
            addStyle(textContent) {
                const style = Object.assign(document.createElement('style'), { textContent });
                const ref = document.head.getElementsByTagName('style')[0] || null;
                document.head.insertBefore(style, ref);
            },
            compilerOptions: { isCustomElement: customElement }
        };
    }

    function bumpVueLoadGen(containerId) {
        global.__vueLoadGen = global.__vueLoadGen || {};
        global.__vueLoadGen[containerId] = (global.__vueLoadGen[containerId] || 0) + 1;
        return global.__vueLoadGen[containerId];
    }

    function isCurrentVueLoad(containerId, gen) {
        return global.__vueLoadGen?.[containerId] === gen
            && !!document.getElementById(containerId);
    }

    function unmountStoredVueApp(containerId) {
        const entry = global.__vueApps?.[containerId];
        if (!entry) return;
        try {
            const app = entry.app || entry;
            if (app && typeof app.unmount === 'function') app.unmount();
        } catch (_) { /* ignore */ }
        delete global.__vueApps[containerId];
    }

    function storeVueApp(containerId, app, props) {
        global.__vueApps = global.__vueApps || {};
        global.__vueApps[containerId] = { app, props };
    }

    global.unmountVuePlugin = function unmountVuePlugin(containerId) {
        bumpVueLoadGen(containerId);
        unmountStoredVueApp(containerId);
    };

    global.updateVuePluginProps = function updateVuePluginProps(containerId, nextProps) {
        const entry = global.__vueApps?.[containerId];
        if (!entry?.props) return false;
        Object.assign(entry.props, normalizeInitialProps(nextProps));
        return true;
    };

    function configureVueRuntime(app, props) {
        app.config.compilerOptions = app.config.compilerOptions || {};
        app.config.compilerOptions.isCustomElement = customElement;
        app.config.warnHandler = (msg, _instance, trace) => {
            if (msg.includes('Failed to resolve component: fluent-')
                || msg.includes('Failed to resolve component: iconify-icon')) {
                return;
            }
            console.warn(`[Vue warn]: ${msg}`, trace);
        };

        if (typeof VxeUI !== 'undefined') {
            if (!global.__vxeEnUsRegistered && typeof VxeUI.setI18n === 'function') {
                global.__vxeEnUsRegistered = true;
                VxeUI.setI18n('en-US', {
                    vxe: {
                        emptyText: 'No data',
                        loadingText: 'Loading...',
                        table: {
                            emptyText: 'No data',
                            allTitle: 'Select All / Cancel',
                            seqTitle: '#',
                            actionTitle: 'Actions',
                            confirmFilter: 'Filter',
                            resetFilter: 'Reset',
                            allFilter: 'All',
                            sortAsc: 'Sort Ascending',
                            sortDesc: 'Sort Descending',
                            filter: 'Enable filter on selected column',
                            customTitle: 'Column Settings',
                            customAll: 'All',
                            customConfirm: 'Confirm',
                            customClose: 'Close',
                            customCancel: 'Cancel',
                            customRestore: 'Restore Default'
                        },
                        pager: {
                            goto: 'Go to',
                            gotoTitle: 'Page',
                            pagesize: '{0} / page',
                            total: '{0} records in total',
                            pageClassifier: '',
                            homePage: 'First',
                            homePageTitle: 'First Page',
                            prevPage: 'Previous Page',
                            prevPageTitle: 'Previous Page',
                            nextPage: 'Next Page',
                            nextPageTitle: 'Next Page',
                            prevJump: 'Previous Pages',
                            prevJumpTitle: 'Previous Pages',
                            nextJump: 'Next Pages',
                            nextJumpTitle: 'Next Pages',
                            endPage: 'Last',
                            endPageTitle: 'Last Page'
                        },
                        select: {
                            clear: 'Clear',
                            allChecked: 'Select All',
                            total: '{0} selected',
                            close: 'Close',
                            search: 'Search',
                            loadingText: 'Loading...',
                            emptyText: 'No data',
                            searchEmpty: 'No matching data!'
                        },
                        button: {
                            confirm: 'Confirm',
                            cancel: 'Cancel',
                            clear: 'Clear'
                        }
                    }
                });
            }
            if (typeof VxeUI.setLanguage === 'function') {
                const lang = global.AclI18n?.getLang ? global.AclI18n.getLang() : 'zh-CN';
                VxeUI.setLanguage(lang && lang.toLowerCase().startsWith('en') ? 'en-US' : 'zh-CN');
            }
            app.use(VxeUI);
        }
        if (typeof VXETable !== 'undefined') app.use(VXETable);
        else if (typeof VxeTable !== 'undefined') app.use(VxeTable);
        else if (typeof global.VXETable !== 'undefined') app.use(global.VXETable);

        if (global.AclHostUi?.injectVueApp) {
            global.AclHostUi.injectVueApp(app, props);
        }
    }

    global.AclEnsureVueLoaderOptions = function () {
        if (!global.vueLoaderOptions) {
            global.vueLoaderOptions = createVueLoaderOptions();
        }
        return global.vueLoaderOptions;
    };
    global.AclConfigureVueApp = configureVueRuntime;

    global.loadVuePlugin = async function loadVuePlugin(containerId, scriptUrl, initialProps = null) {
        const gen = bumpVueLoadGen(containerId);
        unmountStoredVueApp(containerId);

        const cleanUrl = scriptUrl?.split('?')[0] || '';
        const pluginMatch = cleanUrl.match(/\/_content\/([^/]+)\//);
        const pluginId = pluginMatch && pluginMatch[1] !== 'ACLPlugins.Core' ? pluginMatch[1] : '';
        if (global.AclI18n?.loadCatalog) {
            await global.AclI18n.loadCatalog(pluginId);
        }

        if (cleanUrl.endsWith('.vue')) {
            const options = createVueLoaderOptions();
            global.vueLoaderOptions = options;
            const { loadModule } = global['vue3-sfc-loader'];
            const comp = await loadModule(scriptUrl, options);
            if (!isCurrentVueLoad(containerId, gen)) return;
            const props = global.Vue.reactive(normalizeInitialProps(initialProps));
            const app = global.Vue.createApp({
                render: () => {
                    // 在 render 内读取响应式 props，更新页面参数及动作绑定时同步刷新。
                    const pageProps = { ...props };
                    delete pageProps.actions; // 授权集合由 Host 注入的 $can 统一提供。
                    return global.Vue.h(comp, pageProps);
                }
            });
            configureVueRuntime(app, props);
            storeVueApp(containerId, app, props);
            app.mount(`#${containerId}`);
            return;
        }

        if (cleanUrl.endsWith('.jsx')) {
            await global.loadReactPlugin(containerId, scriptUrl, initialProps);
            return;
        }

        const res = await fetch(scriptUrl);
        const scriptContent = await res.text();
        if (!isCurrentVueLoad(containerId, gen)) return;
        const createPluginApp = new Function(`${scriptContent}; return createPluginApp;`)();
        const app = createPluginApp();
        if (app?.use) {
            configureVueRuntime(app);
            storeVueApp(containerId, app, null);
            app.mount(`#${containerId}`);
        }
    };

    function preprocessEsModuleExports(source) {
        const namedFn = source.match(/export\s+default\s+function\s+([A-Za-z_$][\w$]*)/);
        if (namedFn) {
            const fnName = namedFn[1];
            const body = source.replace(/export\s+default\s+function/, 'function');
            return `${body}\n;exports.default = ${fnName};`;
        }

        if (/export\s+default\s+/.test(source)) {
            const body = source.replace(/export\s+default\s+/, 'const __aclDefaultExport = ');
            return `${body}\n;exports.default = __aclDefaultExport;`;
        }

        return source;
    }

    function compileJsx(jsxContent) {
        const prepared = preprocessEsModuleExports(jsxContent);
        return global.Babel.transform(prepared, { presets: ['react'] }).code;
    }

    function resolveReactComponent(compiled) {
        const exports = {};
        const module = { exports };
        const runner = new Function('React', 'exports', 'module', `${compiled}\n;return exports.default || module.exports.default || module.exports;`);
        const Component = runner(global.React, exports, module);
        return typeof Component === 'function' ? Component : null;
    }

    let reactRuntimePromise = null;

    function appendRuntimeScript(relativeSrc) {
        const doc = global.document;
        if (!doc?.head || typeof doc.createElement !== 'function') {
            return Promise.reject(new Error(`无法动态加载脚本: ${relativeSrc}`));
        }
        const resolvedSrc = doc.baseURI ? new URL(relativeSrc, doc.baseURI).href : `/${relativeSrc}`;
        const script = doc.createElement('script');
        script.src = resolvedSrc;
        script.async = false;
        return new Promise((resolve, reject) => {
            script.onload = () => resolve();
            script.onerror = () => {
                if (typeof script.remove === 'function') script.remove();
                else if (typeof doc.head.removeChild === 'function') {
                    try { doc.head.removeChild(script); } catch (_) { /* ignore */ }
                }
                reject(new Error(`脚本加载失败: ${resolvedSrc}`));
            };
            doc.head.appendChild(script);
        });
    }

    function ensureReactRuntime() {
        if (global.React && global.ReactDOM && global.Babel?.transform) {
            return Promise.resolve();
        }
        if (reactRuntimePromise) {
            return reactRuntimePromise;
        }
        const loadReactPair = (async () => {
            if (!global.React) {
                await appendRuntimeScript('lib/react/umd/react.development.js');
            }
            if (!global.ReactDOM) {
                await appendRuntimeScript('lib/react/umd/react-dom.development.js');
            }
        })();
        const loadBabel = global.Babel?.transform
            ? Promise.resolve()
            : appendRuntimeScript('lib/babel/babel.min.js');

        reactRuntimePromise = Promise.all([loadReactPair, loadBabel]).catch((err) => {
            reactRuntimePromise = null;
            throw err;
        });
        return reactRuntimePromise;
    }

    function bumpReactLoadGen(containerId) {
        global.__reactLoadGen = global.__reactLoadGen || {};
        global.__reactLoadGen[containerId] = (global.__reactLoadGen[containerId] || 0) + 1;
        return global.__reactLoadGen[containerId];
    }

    function isCurrentReactLoad(containerId, gen) {
        return global.__reactLoadGen?.[containerId] === gen
            && !!global.document?.getElementById(containerId);
    }

    function unmountStoredReactRoot(containerId) {
        if (global.__reactRoots?.[containerId]) {
            try { global.__reactRoots[containerId].unmount(); } catch (_) { /* ignore */ }
            delete global.__reactRoots[containerId];
        }
    }

    global.loadReactPlugin = async function loadReactPlugin(containerId, scriptUrl, initialProps = null) {
        const gen = bumpReactLoadGen(containerId);
        unmountStoredReactRoot(containerId);

        await ensureReactRuntime();
        if (!isCurrentReactLoad(containerId, gen)) return;
        if (!global.React || !global.ReactDOM) {
            throw new Error('React 运行时未加载');
        }
        if (!global.Babel?.transform) {
            throw new Error('Babel 未加载，无法编译 JSX');
        }

        const fetchUrl = scriptUrl.includes('?') ? scriptUrl : `${scriptUrl}?t=${Date.now()}`;
        const res = await fetch(fetchUrl);
        const jsxContent = await res.text();
        if (!isCurrentReactLoad(containerId, gen)) return;
        const compiled = compileJsx(jsxContent);
        const container = document.getElementById(containerId);
        if (!container) {
            throw new Error(`React 挂载容器不存在: #${containerId}`);
        }

        unmountStoredReactRoot(containerId);

        const hostProps = global.AclHostUi?.getHostProps
            ? global.AclHostUi.getHostProps(normalizeInitialProps(initialProps))
            : normalizeInitialProps(initialProps);

        const Component = resolveReactComponent(compiled);
        if (Component) {
            const root = global.ReactDOM.createRoot(container);
            root.render(global.React.createElement(Component, hostProps));
            global.__reactRoots = global.__reactRoots || {};
            global.__reactRoots[containerId] = root;
            return;
        }

        // 兼容旧版：JSX 自行调用 ReactDOM.render / createRoot
        const legacy = new Function('React', 'ReactDOM', 'containerId', 'host', compiled);
        legacy(global.React, global.ReactDOM, containerId, global.AclHostUi?.createApi?.() || {});
    };

    /**
     * 在任意页面（含 React 定制页）打开实体 Excel 导入弹窗（复用 AclImportModal.vue）。
     * @param {string} entityName 实体名，如 "Supplier"
     * @param {{ domainName?: string, onRefresh?: () => void }} [options]
     */
    global.aclOpenImportModal = async function aclOpenImportModal(entityName, options = {}) {
        if (!entityName) {
            throw new Error('entityName 不能为空');
        }
        if (!global.Vue || !global['vue3-sfc-loader']) {
            throw new Error('Vue 运行时未加载，无法打开导入弹窗');
        }

        const domainName = options.domainName || '';
        const onRefresh = typeof options.onRefresh === 'function' ? options.onRefresh : null;
        const portalId = 'acl-import-modal-portal';

        let portal = document.getElementById(portalId);
        if (!portal) {
            portal = document.createElement('div');
            portal.id = portalId;
            document.body.appendChild(portal);
        }

        if (global.__aclImportModalApp) {
            try { global.__aclImportModalApp.unmount(); } catch (_) { /* ignore */ }
            global.__aclImportModalApp = null;
        }

        if (global.AclI18n?.loadCatalog) {
            await global.AclI18n.loadCatalog('');
        }

        const { loadModule } = global['vue3-sfc-loader'];
        const loaderOptions = createVueLoaderOptions();
        const AclImportModal = await loadModule(
            '/_content/ACLPlugins.Core/vue-components/views/components/AclImportModal.vue',
            loaderOptions
        );

        const app = global.Vue.createApp({
            components: { AclImportModal },
            data() {
                return {
                    visible: true,
                    entityName,
                    domainName
                };
            },
            methods: {
                handleRefresh() {
                    if (onRefresh) {
                        onRefresh();
                    } else if (global.AclHostUi?.dispatchEntityTableRefresh) {
                        global.AclHostUi.dispatchEntityTableRefresh();
                    }
                },
                handleVisibleChange(val) {
                    this.visible = val;
                    if (!val) {
                        setTimeout(() => {
                            try { app.unmount(); } catch (_) { /* ignore */ }
                            if (global.__aclImportModalApp === app) {
                                global.__aclImportModalApp = null;
                            }
                        }, 200);
                    }
                }
            },
            template: `
                <AclImportModal
                    :visible="visible"
                    :entity-name="entityName"
                    :domain-name="domainName"
                    @update:visible="handleVisibleChange"
                    @refresh="handleRefresh" />
            `
        });

        configureVueRuntime(app);
        global.__aclImportModalApp = app;
        app.mount(`#${portalId}`);
    };
})(window);
