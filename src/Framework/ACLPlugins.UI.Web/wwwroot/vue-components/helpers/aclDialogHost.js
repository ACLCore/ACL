import { getBrowserDataSourceTransport } from './dataSourceTransport.js';
/**
 * 命令 / 插件侧 Vue 弹窗统一挂载器。
 * 复用 Host 的 vue3-sfc-loader 约定，避免各命令重复拼 fluent-dialog 壳。
 */

let dialogSeq = 0;

function createLoaderOptions() {
  return {
    moduleCache: { vue: window.Vue },
    async getFile(url) {
      const cleanUrl = url.split('?')[0];
      let type;
      if (cleanUrl.endsWith('.vue')) type = '.vue';
      else if (cleanUrl.endsWith('.js') || cleanUrl.endsWith('.mjs')) type = '.mjs';
      else if (cleanUrl.endsWith('.css')) type = '.css';
      else if (cleanUrl.endsWith('.json')) type = '.json';

      const fetchUrl = url.includes('?') ? url : `${url}?t=${Date.now()}`;
      const res = await fetch(fetchUrl);
      return {
        type,
        getContentData: asBinary => (asBinary ? res.arrayBuffer() : res.text())
      };
    },
    addStyle(textContent) {
      const style = Object.assign(document.createElement('style'), { textContent });
      document.head.appendChild(style);
    },
    compilerOptions: {
      isCustomElement: tag => typeof tag === 'string' && (tag.startsWith('fluent-') || tag === 'iconify-icon')
    }
  };
}

function configureVueApp(app, context = {}) {
  app.config.compilerOptions = app.config.compilerOptions || {};
  app.config.compilerOptions.isCustomElement = tag =>
    typeof tag === 'string' && (tag.startsWith('fluent-') || tag === 'iconify-icon');

  app.config.warnHandler = (msg, instance, trace) => {
    if (msg.includes('Failed to resolve component: fluent-')
      || msg.includes('Failed to resolve component: iconify-icon')) {
      return;
    }
    console.warn(`[Vue warn]: ${msg}`, trace);
  };

  const win = typeof window !== 'undefined' ? window : (typeof globalThis !== 'undefined' ? globalThis : {});
  const toast = context.$toast || (win.AclHostUi?.createApi?.().toast) || {
    success: (msg) => win.HostUI?.showSuccess(msg),
    error: (msg) => win.HostUI?.showError(msg),
    warning: (msg) => win.HostUI?.showWarning(msg),
    info: (msg) => win.HostUI?.showInfo(msg)
  };
  app.config.globalProperties.$toast = toast;

  if (win.AclHostUi?.injectVueApp) {
    win.AclHostUi.injectVueApp(app);
  }

  if (typeof VxeUI !== 'undefined') app.use(VxeUI);
  if (typeof VXETable !== 'undefined') app.use(VXETable);
  else if (typeof VxeTable !== 'undefined') app.use(VxeTable);
  else if (typeof win.VXETable !== 'undefined') app.use(win.VXETable);
}

export async function loadVueComponent(componentUrl) {
  if (!window.Vue) throw new Error('Vue 未加载');
  if (!window['vue3-sfc-loader']?.loadModule) throw new Error('vue3-sfc-loader 未加载');

  const { loadModule } = window['vue3-sfc-loader'];
  return loadModule(componentUrl, createLoaderOptions());
}

/**
 * 挂载业务 Vue 弹窗组件。
 * @param {string} componentUrl .vue 组件地址
 * @param {object} props 传给组件的 props
 * @param {object} context 命令上下文（$toast 等）
 * @returns {{ close: Function, app: import('vue').App }}
 */
export async function openComponentDialog(componentUrl, props = {}, context = {}) {
  const component = await loadVueComponent(componentUrl);
  const containerId = `acl-dialog-host-${++dialogSeq}`;
  const container = document.createElement('div');
  container.id = containerId;
  document.body.appendChild(container);

  let closed = false;
  const close = () => {
    if (closed) return;
    closed = true;
    app.unmount();
    container.remove();
  };

  const mergedProps = {
    ...props,
    onRequestClose: () => {
      props.onRequestClose?.();
      close();
    }
  };

  const app = window.Vue.createApp(component, mergedProps);
  configureVueApp(app, context);
  app.mount(`#${containerId}`);

  return { close, app };
}

/** Resolve the shared picker to a result, or null when cancelled. Business submission belongs to the caller. */
export function openSelectionDialog(options,context={}) {
  return new Promise((resolve,reject)=>{
    let host=null,settled=false;
    const finish=(error,result=null)=>{
      if(settled)return;
      settled=true;host?.close();
      if(error)reject(error);else resolve(result);
    };
    openComponentDialog('/_content/ACLPlugins.Core/vue-components/AclModalPicker.vue',{
      visible:true,sourceKey:options.sourceKey,
      transport:options.transport || getBrowserDataSourceTransport(),
      parameters:options.parameters || {},initialKeys:options.initialKeys || [],
      multiple:options.multiple ?? true,lockedKeys:options.lockedKeys || [],
      authorizationContext:options.authorizationContext || null,
      onConfirm:result=>finish(null,result),
      'onUpdate:visible':visible=>{if(!visible)finish(null);}
    },context).then(value=>{host=value;if(settled)host.close();},finish);
  });
}
