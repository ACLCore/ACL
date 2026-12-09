<template>
  <div class="acl-layout-panel">
    <div v-if="title" class="acl-layout-panel-title">{{ title }}</div>
    <div class="acl-layout-panel-body">
      <div v-if="error" class="acl-layout-empty">{{ error }}</div>
      <div v-else-if="!resolved" class="acl-layout-empty">加载中…</div>
      <component
        v-else
        :is="resolved"
        :entity-name="entityName"
        :selection="selection"
        :panel-key="panelKey"
        :title="title"
        :root-ui-config="rootUiConfig"
        :children-meta="childrenMeta" />
    </div>
  </div>
</template>

<script>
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
      isCustomElement: tag =>
        typeof tag === 'string'
        && (tag.startsWith('fluent-') || tag === 'iconify-icon')
    }
  };
}

const panelCache = Object.create(null);

async function loadPanelModule(scriptUrl) {
  if (panelCache[scriptUrl]) return panelCache[scriptUrl];

  const registry = window.__aclLayoutPanels__;
  if (registry && typeof registry[scriptUrl] === 'function') {
    panelCache[scriptUrl] = registry[scriptUrl]();
    return panelCache[scriptUrl];
  }
  if (registry && registry[scriptUrl]) {
    panelCache[scriptUrl] = registry[scriptUrl];
    return panelCache[scriptUrl];
  }

  if (!window['vue3-sfc-loader']?.loadModule) {
    throw new Error('vue3-sfc-loader 未加载');
  }
  const mod = await window['vue3-sfc-loader'].loadModule(scriptUrl, createLoaderOptions());
  panelCache[scriptUrl] = mod?.default || mod;
  return panelCache[scriptUrl];
}

export default {
  name: 'PageLayoutPanel',
  props: {
    scriptUrl: { type: String, required: true },
    panelKey: { type: String, default: '' },
    title: { type: String, default: '' },
    entityName: { type: String, default: '' },
    selection: { type: Object, default: () => ({}) },
    rootUiConfig: { type: Object, default: null },
    childrenMeta: { type: Array, default: () => [] }
  },
  data() {
    return {
      resolved: null,
      error: ''
    };
  },
  watch: {
    scriptUrl: {
      immediate: true,
      handler(url) {
        this.load(url);
      }
    }
  },
  methods: {
    async load(url) {
      this.resolved = null;
      this.error = '';
      if (!url) {
        this.error = '未配置 Panel ScriptUrl';
        return;
      }
      try {
        this.resolved = await loadPanelModule(url);
      } catch (e) {
        console.warn('[PageLayoutPanel] load failed', url, e);
        this.error = e?.message || '面板加载失败';
      }
    }
  }
};
</script>

<style scoped>
.acl-layout-panel {
  flex: 1 1 0;
  min-height: 0;
  display: flex;
  flex-direction: column;
  overflow: hidden;
}
.acl-layout-panel-title {
  flex: 0 0 auto;
  padding: 6px 10px;
  font-size: 12px;
  color: var(--acl-color-text-secondary, #909399);
  border-bottom: 1px solid var(--acl-color-border-light, #e8e8e8);
}
.acl-layout-panel-body {
  flex: 1 1 0;
  min-height: 0;
  display: flex;
  flex-direction: column;
  overflow: hidden;
}
.acl-layout-empty {
  flex: 1;
  display: flex;
  align-items: center;
  justify-content: center;
  color: var(--acl-color-text-secondary, #909399);
  font-size: 12px;
}
</style>
