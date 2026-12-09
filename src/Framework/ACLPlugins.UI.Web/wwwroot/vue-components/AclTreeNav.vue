<template>
  <div class="acl-tree-nav-root" :class="rootClass">
    <div class="acl-tree-nav-header">
      <div class="acl-tree-nav-title">
        <span>{{ title }}</span>
        <span v-if="showCount" class="acl-tree-nav-count">({{ count }})</span>
      </div>
      <div v-if="$slots['header-actions']">
        <slot name="header-actions"></slot>
      </div>
    </div>

    <div v-if="showSearch" class="acl-tree-nav-search">
      <div class="acl-tree-nav-search-box">
        <span class="acl-tree-nav-search-icon">
          <iconify-icon icon="fluent:search-16-regular"></iconify-icon>
        </span>
        <input
          v-model="search"
          class="acl-tree-nav-search-input"
          type="text"
          :placeholder="searchPlaceholder" />
        <span
          v-if="search"
          class="acl-tree-nav-search-clear"
          title="清空搜索"
          @click="search = ''">
          <iconify-icon icon="fluent:dismiss-12-regular"></iconify-icon>
        </span>
      </div>
    </div>

    <div class="acl-tree-nav-body">
      <p v-if="visibleRows.length === 0" class="acl-tree-nav-empty">{{ emptyText }}</p>
      <div
        v-for="row in visibleRows"
        :key="row.node.key"
        class="acl-tree-row"
        :class="{ 'is-active': row.node.key === selectedKey }"
        :style="{ paddingLeft: (row.depth * indentPx + 6) + 'px' }"
        @click="$emit('select', row.node)">
        <div class="acl-tree-toggle" @click.stop="toggle(row.node)">
          <iconify-icon
            v-if="row.hasChildren"
            :icon="isOpen(row.node) || searching ? 'fluent:chevron-down-12-regular' : 'fluent:chevron-right-12-regular'"
            class="acl-tree-toggle-icon">
          </iconify-icon>
        </div>
        <div v-if="row.hasChildren || row.node.kind === 'group'" class="acl-tree-icon">
          <iconify-icon
            :icon="isOpen(row.node) || searching ? 'fluent:folder-open-16-regular' : 'fluent:folder-16-regular'"
            class="acl-tree-node-icon acl-tree-node-icon--folder">
          </iconify-icon>
        </div>
        <div
          class="acl-tree-content"
          :title="row.node.code && row.node.code !== row.node.title ? row.node.title + ' (' + row.node.code + ')' : row.node.title">
          <span class="acl-tree-nav-ellipsis">{{ row.node.title }}</span>
          <span v-if="row.node.code && row.node.code !== row.node.title && row.node.kind !== 'group'" class="acl-tree-nav-code">{{ row.node.code }}</span>
          <span v-if="row.node.badge" class="acl-tree-pill">{{ row.node.badge }}</span>
        </div>
        <div v-if="$slots.actions" class="acl-tree-actions" @click.stop>
          <slot name="actions" :node="row.node"></slot>
        </div>
      </div>
    </div>

    <div v-if="$slots.footer" class="acl-tree-nav-footer">
      <slot name="footer"></slot>
    </div>
  </div>
</template>

<script>
/**
 * Vue 侧目录树，与 Blazor AclTreeNav 视觉对齐。
 * 节点约定：{ key, parentKey?, title, code?, badge?, order?, alwaysVisible? }
 * 目录操作通过 header-actions / footer 插槽放置公共工具栏；模型数据操作留在右侧列表。
 */
export default {
  name: 'AclTreeNav',
  props: {
    nodes: { type: Array, default: () => [] },
    selectedKey: { type: [String, Number], default: null },
    title: { type: String, default: '目录' },
    count: { type: Number, default: null },
    showCount: { type: Boolean, default: true },
    showSearch: { type: Boolean, default: true },
    searchPlaceholder: { type: String, default: '搜索编码或名称...' },
    emptyText: { type: String, default: '暂无匹配数据' },
    indentPx: { type: Number, default: 12 },
    rootClass: { type: String, default: '' }
  },
  emits: ['select'],
  data() {
    return {
      search: '',
      collapsed: {}
    };
  },
  computed: {
    searching() {
      return this.search.trim().length > 0;
    },
    visibleRows() {
      const ordered = (this.nodes || []).slice().sort((a, b) => (a.order || 0) - (b.order || 0));
      const keys = new Set(ordered.map(n => n.key));
      const children = new Map();
      const roots = [];
      ordered.forEach(node => {
        if (node.parentKey && keys.has(node.parentKey)) {
          if (!children.has(node.parentKey)) children.set(node.parentKey, []);
          children.get(node.parentKey).push(node);
        } else {
          roots.push(node);
        }
      });
      const query = this.search.trim().toLowerCase();
      const hit = (node) => {
        const title = String(node.title || '').toLowerCase();
        const code = String(node.code || '').toLowerCase();
        return title.includes(query) || code.includes(query);
      };
      const childHit = (node) => (children.get(node.key) || []).some(child => hit(child) || childHit(child));
      const rows = [];
      const walk = (node, depth) => {
        const kids = children.get(node.key) || [];
        if (!query || hit(node) || childHit(node) || node.alwaysVisible) {
          rows.push({ node, depth, hasChildren: kids.length > 0 });
          if (query || !this.collapsed[node.key]) kids.forEach(child => walk(child, depth + 1));
        }
      };
      roots.forEach(root => walk(root, 0));
      return rows;
    }
  },
  methods: {
    isOpen(node) {
      return !this.collapsed[node.key];
    },
    toggle(node) {
      this.collapsed = { ...this.collapsed, [node.key]: !this.collapsed[node.key] };
    }
  }
};
</script>

<style scoped>
.acl-tree-nav-root {
  background: var(--acl-color-bg-card);
  border: 1px solid var(--acl-color-border);
  border-radius: var(--acl-border-radius-card, 6px);
  display: flex;
  flex-direction: column;
  height: 100%;
  min-height: 0;
  overflow: hidden;
  font-family: var(--acl-font-family);
  color: var(--acl-color-text-primary);
  font-size: var(--acl-font-size-base, 12px);
}
.acl-tree-nav-header {
  padding: 8px 10px;
  border-bottom: 1px solid var(--acl-color-border-light, var(--acl-color-border));
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}
.acl-tree-nav-search {
  padding: 8px 10px 4px 10px;
  box-sizing: border-box;
}
.acl-tree-nav-search-box {
  position: relative;
  display: flex;
  align-items: center;
  width: 100%;
  height: 28px;
  background-color: var(--acl-color-bg-hover);
  border: 1px solid var(--acl-color-border-light, var(--acl-color-border));
  border-radius: 6px;
  padding: 0 8px;
  box-sizing: border-box;
  transition: all 0.15s ease-in-out;
}
.acl-tree-nav-search-box:focus-within {
  background-color: var(--acl-color-bg-card);
  border-color: var(--acl-color-primary);
  box-shadow: 0 0 0 2px var(--acl-color-bg-selected);
}
.acl-tree-nav-search-icon {
  display: flex;
  align-items: center;
  color: var(--acl-color-text-muted);
  margin-right: 6px;
  flex-shrink: 0;
  font-size: 14px;
}
.acl-tree-nav-search-input {
  flex: 1;
  border: none !important;
  outline: none !important;
  background: transparent !important;
  font-size: 11px;
  color: var(--acl-color-text-primary);
  padding: 0 !important;
  min-width: 0;
  font-family: var(--acl-font-family);
}
.acl-tree-nav-search-input::placeholder {
  color: var(--acl-color-text-muted);
}
.acl-tree-nav-search-clear {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 16px;
  height: 16px;
  border-radius: 50%;
  color: var(--acl-color-text-muted);
  cursor: pointer;
  flex-shrink: 0;
  transition: background-color 0.15s, color 0.15s;
}
.acl-tree-nav-search-clear:hover {
  background-color: var(--acl-color-border-light, var(--acl-color-bg-hover));
  color: var(--acl-color-text-primary);
}
.acl-tree-nav-title { font-weight: 600; display: flex; align-items: center; gap: 6px; }
.acl-tree-nav-count { font-size: var(--acl-font-size-sm, 11px); color: var(--acl-color-text-muted); font-weight: normal; }
.acl-tree-nav-body { flex: 1; overflow-y: auto; padding: 6px 4px; display: flex; flex-direction: column; gap: 2px; }
.acl-tree-nav-footer {
  display: flex;
  gap: 6px;
  padding: 8px;
  border-top: 1px solid var(--acl-color-border-light, var(--acl-color-border));
}
.acl-tree-nav-footer > * { flex: 1; }
.acl-tree-nav-empty { color: var(--acl-color-text-muted); margin: 0; padding: 24px 8px; text-align: center; }
.acl-tree-nav-ellipsis {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: 12px;
}
.acl-tree-nav-code {
  font-size: 11px;
  opacity: 0.6;
  font-weight: normal;
  font-family: var(--acl-font-family-mono, monospace);
}
.acl-tree-row {
  position: relative;
  display: flex;
  align-items: center;
  height: 24px;
  border-radius: var(--acl-btn-border-radius, 4px);
  cursor: pointer;
  color: var(--acl-color-text-primary);
  padding-right: 6px;
  transition: background-color 0.12s ease;
  font-size: 12px;
}
.acl-tree-row:hover { background: var(--acl-color-bg-hover); }
.acl-tree-row.is-active { background: var(--acl-color-bg-selected); color: var(--acl-color-primary); font-weight: 600; }
.acl-tree-row.is-active::before {
  content: "";
  position: absolute;
  left: 2px;
  top: 4px;
  bottom: 4px;
  width: 3px;
  border-radius: 2px;
  background: var(--acl-color-primary);
}
.acl-tree-toggle {
  width: 16px;
  height: 16px;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  color: var(--acl-color-text-muted);
  border-radius: 2px;
  transition: color 0.15s, background-color 0.15s;
}
.acl-tree-toggle:hover {
  color: var(--acl-color-text-primary);
  background: var(--acl-color-bg-hover);
}
.acl-tree-toggle-icon {
  font-size: 11px;
  display: block;
}
.acl-tree-icon {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 16px;
  margin-right: 3px;
  flex-shrink: 0;
  color: var(--acl-color-text-secondary);
}
.acl-tree-node-icon {
  font-size: 13px;
}
.acl-tree-node-icon--folder {
  color: var(--acl-color-warning);
}
.acl-tree-row.is-active .acl-tree-icon {
  color: var(--acl-color-primary);
}
.acl-tree-content { flex: 1; min-width: 0; display: flex; align-items: center; gap: 5px; }
.acl-tree-actions { display: flex; gap: 1px; opacity: 0; flex-shrink: 0; }
.acl-tree-row:hover .acl-tree-actions, .acl-tree-row.is-active .acl-tree-actions { opacity: 1; }
.acl-tree-pill {
  font-size: 10px;
  padding: 0 4px;
  border-radius: 8px;
  background: var(--acl-color-bg-hover);
  color: var(--acl-color-text-muted);
  line-height: 14px;
  flex-shrink: 0;
  font-weight: 500;
}
.acl-tree-row.is-active .acl-tree-pill {
  background: var(--acl-color-bg-selected);
  color: var(--acl-color-primary);
}
</style>
