<template>
  <div class="acl-layout-host" :style="hostStyle">
    <template v-for="(node, idx) in shownNodes" :key="idx">
      <PageResizer
        v-if="kindOf(node) === 'splitter'"
        @update-height="onStackResize" />

      <PageColumnResizer
        v-else-if="kindOf(node) === 'colsplitter'"
        @update-width="onColResize" />

      <PageLayoutHost
        v-else-if="isContainer(node)"
        class="acl-layout-pane"
        :style="paneStyle(node)"
        :node="node"
        :entity-name="entityName"
        :children-meta="childrenMeta"
        :root-ui-config="rootUiConfig"
        :selection="selection"
        :master-row="masterRow"
        @update:selection="$emit('update:selection', $event)"
        @saved="$emit('saved')"
        @active-tab="onActiveTab" />

      <div
        v-else-if="kindOf(node) === 'content'"
        class="acl-layout-pane acl-layout-content"
        :style="paneStyle(node)">
        <AclPageRenderer
          v-if="contentOf(node) === 'master'"
          :entity-name="entityName"
          :ui-config-override="rootUiConfig"
          :record-id="masterId"
          suppress-child-panel
          @row-selected="payload => setSelection('__master__', payload)"
          @saved="$emit('saved')" />

        <AclPageRenderer
          v-else-if="contentOf(node) === 'child' && resolveChild(node) && hasMasterId"
          :entity-name="childViewKey(resolveChild(node))"
          :parent-id="masterId"
          :parent-field="resolveChild(node).parentField"
          :parent-entity-name="entityName"
          :row-filter="childFilterOf(node)"
          suppress-child-panel
          @row-selected="payload => setSelection(childProp(node), payload)" />

        <div v-else-if="contentOf(node) === 'child' && resolveChild(node)" class="acl-layout-empty">
          请先选择主记录
        </div>

        <div v-else-if="contentOf(node) === 'part'" class="acl-layout-part">
          <AclPageRenderer
            v-if="partRecordIdOf(node)"
            :entity-name="partViewCode(node)"
            :record-id="partRecordIdOf(node)"
            :context="partContextOf(node)"
            suppress-child-panel
            @saved="$emit('saved')" />
          <div v-else class="acl-layout-empty">暂无关联内容</div>
        </div>

        <div v-else-if="contentOf(node) === 'childrenof' && hasSelection(selectionOf(node))" class="acl-layout-grandchild-fill">
          <div v-if="grandchildrenOf(node).length === 0" class="acl-layout-empty">
            无下级明细
          </div>
          <AclPageRenderer
            v-else-if="grandchildrenOf(node).length === 1"
            :entity-name="childViewKey(grandchildrenOf(node)[0])"
            :parent-id="selectionOf(node)"
            :parent-field="grandchildrenOf(node)[0].parentField"
            :parent-entity-name="resolveChild(node)?.childEntityName"
            suppress-child-panel />
          <PageChildTabs
            v-else
            :children="grandchildrenOf(node)"
            :parent-id="selectionOf(node)"
            :parent-entity-name="resolveChild(node)?.childEntityName"
            suppress-child-panel />
        </div>

        <PageLayoutPanel
          v-else-if="contentOf(node) === 'panel' && panelUrl(node)"
          :script-url="panelUrl(node)"
          :panel-key="panelKey(node)"
          :title="panelTitle(node)"
          :entity-name="entityName"
          :selection="selection"
          :root-ui-config="rootUiConfig"
          :children-meta="childrenMeta" />
        <div v-else-if="contentOf(node) === 'panel'" class="acl-layout-empty">
          未配置 Panel ScriptUrl
        </div>
      </div>

      <!-- Row / Column 仅含一个 Content 时上面已处理；Tabs：多个 Child Content -->
      <div
        v-else-if="isTabsPane(node)"
        class="acl-layout-pane acl-layout-content"
        :style="paneStyle(node)">
        <PageChildTabs
          :children="tabChildrenFrom(node)"
          :parent-id="masterId"
          :parent-entity-name="entityName"
          :master-row="resolvedMasterRow"
          suppress-child-panel
          @active-tab="onActiveTab"
          @row-selected="({ childProperty, id }) => setSelection(childProperty, id)" />
      </div>
    </template>
  </div>
</template>

<script>
import { defineAsyncComponent } from 'vue';
import PageResizer from './PageResizer.vue';
import PageColumnResizer from './PageColumnResizer.vue';
import PageChildTabs from './PageChildTabs.vue';
import PageLayoutPanel from './PageLayoutPanel.vue';
import { partRecordId, pickField, withAttachmentTab, isAttachmentsFlag } from '../helpers/viewPageMode.js';

export default {
  name: 'PageLayoutHost',
  components: {
    PageResizer,
    PageColumnResizer,
    PageChildTabs,
    PageLayoutPanel,
    AclPageRenderer: defineAsyncComponent(() => import('../AclPageRenderer.vue')),
    PageLayoutHost: defineAsyncComponent(() => import('./PageLayoutHost.vue'))
  },
  props: {
    node: { type: Object, required: true },
    entityName: { type: String, required: true },
    childrenMeta: { type: Array, default: () => [] },
    /** 根页已拉取的 uiConfig，供 Master 槽复用，避免重复请求 meta */
    rootUiConfig: { type: Object, default: null },
    selection: { type: Object, default: () => ({}) },
    masterRow: { type: Object, default: null }
  },
  emits: ['update:selection', 'saved', 'active-tab'],
  data() {
    return {
      stackSplitPercent: null,
      colSplitPercent: null,
      grandchildCache: {},
      activeChildTab: ''
    };
  },
  computed: {
    kind() {
      return this.kindOf(this.node);
    },
    isHorizontal() {
      if (this.kind === 'columngroup') return true;
      // Row 下仅包一层 ColumnGroup 时，本层按横排渲染
      const nodes = this.rawNodes;
      if (this.kind === 'row' && nodes.length === 1 && this.kindOf(nodes[0]) === 'columngroup') {
        return true;
      }
      return false;
    },
    hostStyle() {
      return {
        display: 'flex',
        flexDirection: this.isHorizontal ? 'row' : 'column',
        flex: '1 1 0',
        minHeight: '0',
        minWidth: '0',
        overflow: 'hidden',
        height: '100%',
        width: '100%'
      };
    },
    rawNodes() {
      return this.node.nodes || this.node.Nodes || [];
    },
    /** 展开：单 Content 直接显示；Tabs 合成一页；否则原样（并在横排插入分割条） */
    shownNodes() {
      const nodes = this.displayNodes;
      const activeNodes = nodes.filter((n, idx) => this.nodeVisible(n, idx));
      // 布局节点统一按依赖裁剪：主记录、子记录都未准备好时不占位。
      return activeNodes.map(node => this.removeUnboundChild(node)).filter(Boolean);
    },
    displayNodes() {
      const nodes = this.rawNodes;
      const presentation = String(this.node.presentation || this.node.Presentation || '').toLowerCase();

      // Row/Column 下多个 Child/Part/Panel Content + Tabs → 合成 tabs 面板
      if (presentation === 'tabs') {
        const tabContents = nodes.filter(n =>
          this.kindOf(n) === 'content'
          && ['child', 'part', 'panel'].includes(this.contentOf(n)));
        if (tabContents.length > 0) {
          return [{
            kind: 'TabsPane',
            size: this.sizeOf(this.node) || '*',
            _tabContents: tabContents
          }];
        }
      }

      // Row/Column 下仅一个 Content：提升为当前层显示项（带上行尺寸）
      if ((this.kind === 'row' || this.kind === 'column') && nodes.length === 1 && this.kindOf(nodes[0]) === 'content') {
        return [{ ...nodes[0], size: this.sizeOf(this.node) || this.sizeOf(nodes[0]) }];
      }

      // Row 下仅一个 ColumnGroup：直接展开为当前层横排（分割条仅来自元数据里的 Splitter，不自动插入）
      if (this.kind === 'row' && nodes.length === 1 && this.kindOf(nodes[0]) === 'columngroup') {
        return this.mapHorizontalNodes(nodes[0].nodes || nodes[0].Nodes || []);
      }

      if (this.isHorizontal) {
        return this.mapHorizontalNodes(nodes);
      }
      return nodes;
    },
    hasMasterId() {
      const id = this.masterId;
      return id !== null && id !== undefined && id !== '' && id !== 0 && id !== '0';
    },
    masterId() {
      const row = this.resolvedMasterRow;
      if (row && (row.id != null || row.Id != null)) return row.id ?? row.Id;
      const sel = this.selection['__master__'];
      if (sel && typeof sel === 'object') return sel.id ?? sel.Id;
      return sel ?? null;
    },
    resolvedMasterRow() {
      return this.masterRow || this.selection['__masterRow__'] || null;
    },
  },
  methods: {
    isChildContent(n) {
      if (!n) return false;
      return this.kindOf(n) === 'content'
        && ['child', 'childrenof'].includes(this.contentOf(n));
    },
    childLayoutNodes(n) {
      if (!n) return [];
      if (this.isTabsPane(n)) return n._tabContents || n._TabContents || [];
      return n.nodes || n.Nodes || [];
    },
    removeUnboundChild(n) {
      if (!n) return null;
      const kind = this.kindOf(n);
      if (this.isChildContent(n) && !this.hasMasterId) return null;
      if (this.contentOf(n) === 'childrenof' && !this.hasSelection(this.selectionOf(n))) return null;
      if ((kind === 'splitter' || kind === 'colsplitter') && !this.hasMasterId) return null;

      const children = this.childLayoutNodes(n);
      if (!children.length) {
        // 自定义布局里常见的 Row("Auto") 空占位，在无主记录时一并移除。
        return kind === 'row' || kind === 'column' || kind === 'stack' || kind === 'columngroup'
          || this.isTabsPane(n) ? null : n;
      }

      let filtered = children.map(child => this.removeUnboundChild(child)).filter(Boolean);
      if (!filtered.length) return null;
      if (filtered.length !== children.length) {
        // 依赖节点被移除后，同行的拖拽分隔条也必须移除，避免留下空栏。
        filtered = filtered.filter(child => {
          const childKind = this.kindOf(child);
          return childKind !== 'splitter' && childKind !== 'colsplitter';
        });
        if (!filtered.length) return null;
      }
      if (filtered.length === children.length) return n;

      if (this.isTabsPane(n)) return null;
      const copy = { ...n };
      if (Array.isArray(n.nodes)) copy.nodes = filtered;
      else if (Array.isArray(n.Nodes)) copy.Nodes = filtered;
      return copy;
    },
    hasSelection(value) {
      return value !== null && value !== undefined && value !== '' && value !== 0 && value !== '0';
    },
    kindOf(n) {
      if (!n) return '';
      if (n.kind === 'TabsPane' || n.Kind === 'TabsPane') return 'tabspane';
      return String(n.kind || n.Kind || '').toLowerCase();
    },
    contentOf(n) {
      return String(n.content || n.Content || '').toLowerCase();
    },
    sizeOf(n) {
      return String(n.size || n.Size || '*').trim();
    },
    childProp(n) {
      return n.childProperty || n.ChildProperty || '';
    },
    childFilterOf(n) {
      const f = n.childFilter || n.ChildFilter;
      if (!f) return null;
      const field = f.field || f.Field;
      const value = f.value ?? f.Value;
      if (!field) return null;
      return { field, value: value == null ? '' : String(value) };
    },
    panelUrl(n) {
      return n.scriptUrl || n.ScriptUrl || '';
    },
    panelKey(n) {
      return n.panelKey || n.PanelKey || '';
    },
    panelTitle(n) {
      return n.title || n.Title || '';
    },
    isContainer(n) {
      const k = this.kindOf(n);
      return k === 'stack' || k === 'row' || k === 'column' || k === 'columngroup';
    },
    isTabsPane(n) {
      return this.kindOf(n) === 'tabspane';
    },
    mapHorizontalNodes(nodes) {
      // 元数据里的 Splitter（.Column("Auto")）→ 前端 colsplitter；不再在每两列间自动插入
      return (nodes || []).map(n => {
        if (this.kindOf(n) === 'splitter') return { kind: 'ColSplitter' };
        return n;
      });
    },
    paneStyle(n) {
      const size = this.sizeOf(n);
      const contentNodes = this.shownNodes.filter(x =>
        this.kindOf(x) !== 'splitter' && this.kindOf(x) !== 'colsplitter');
      const contentIdx = contentNodes.indexOf(n);

      if (!this.isHorizontal && contentIdx === 0 && this.stackSplitPercent != null && contentNodes.length > 1) {
        return { flex: `0 0 ${this.stackSplitPercent}%`, minHeight: 0, minWidth: 0, overflow: 'hidden' };
      }
      if (this.isHorizontal && contentIdx === 0 && this.colSplitPercent != null && contentNodes.length > 1) {
        return { flex: `0 0 ${this.colSplitPercent}%`, minHeight: 0, minWidth: 0, overflow: 'hidden' };
      }
      // ColumnGroup 横排时，子 Column 的尺寸在递归 host 的 node.Size 上
      if (this.isHorizontal || this.kind === 'stack' || this.kind === 'row') {
        if (size.endsWith('%')) {
          const pct = parseFloat(size);
          if (Number.isFinite(pct)) {
            return { flex: `0 0 ${pct}%`, minHeight: 0, minWidth: 0, overflow: 'hidden' };
          }
        }
        const star = size.match(/^(\d*)\*$/);
        if (star) {
          const w = star[1] ? parseInt(star[1], 10) : 1;
          return { flex: `${w} 1 0`, minHeight: 0, minWidth: 0, overflow: 'hidden' };
        }
      }
      return { flex: '1 1 0', minHeight: 0, minWidth: 0, overflow: 'hidden' };
    },
    onStackResize(pct) { this.stackSplitPercent = pct; },
    onColResize(pct) { this.colSplitPercent = pct; },
    onActiveTab(prop) {
      this.activeChildTab = prop || '';
      this.$emit('active-tab', this.activeChildTab);
    },
    containsTabs(n) {
      if (!n) return false;
      if (this.isTabsPane(n)) return true;
      if (String(n.presentation || n.Presentation || '').toLowerCase() === 'tabs') return true;
      return (n.nodes || n.Nodes || []).some(c => this.containsTabs(c));
    },
    childrenOfProp(n) {
      if (!n) return '';
      if (this.kindOf(n) === 'content' && this.contentOf(n) === 'childrenof') return this.childProp(n);
      const nodes = n.nodes || n.Nodes || [];
      if (nodes.length === 1) return this.childrenOfProp(nodes[0]);
      return '';
    },
    nodeVisible(n, idx) {
      const nodes = this.displayNodes;
      if (!nodes.some(x => this.containsTabs(x))) return true;
      const prop = this.childrenOfProp(n);
      if (prop && this.activeChildTab && prop !== this.activeChildTab) return false;
      if (this.kindOf(n) === 'colsplitter') {
        const nextProp = this.childrenOfProp(nodes[idx + 1]);
        if (nextProp && this.activeChildTab && nextProp !== this.activeChildTab) return false;
      }
      return true;
    },
    resolveChild(n) {
      const prop = this.childProp(n);
      if (!prop) return null;
      return (this.childrenMeta || []).find(c =>
        String(c.propertyName || c.PropertyName) === prop
      ) || null;
    },
    childViewKey(child) {
      if (!child) return '';
      return child.viewCode || child.ViewCode || child.childEntityName || child.ChildEntityName || '';
    },
    childLabel(n) {
      const c = this.resolveChild(n);
      return (c && (c.label || c.Label || c.propertyName || c.PropertyName)) || '子表记录';
    },
    selectionOf(n) {
      const prop = this.childProp(n);
      return prop ? this.selection[prop] : null;
    },
    partViewCode(n) {
      return n.viewCode || n.ViewCode || '';
    },
    partBindField(n) {
      return n.bindField || n.BindField || '';
    },
    partRecordIdOf(n) {
      const bind = this.partBindField(n) || 'Id';
      const fromRow = partRecordId(this.resolvedMasterRow, bind);
      if (fromRow) return fromRow;
      if (String(bind).toLowerCase() === 'id') return this.masterId;
      return null;
    },
    partContextOf(n) {
      const fields = n.passFields || n.PassFields || [];
      const ctx = {};
      fields.forEach(f => {
        const val = pickField(this.masterRow, f);
        if (val !== undefined) ctx[f] = val;
      });
      return ctx;
    },
    setSelection(key, payload) {
      if (!key) return;
      const id = payload && typeof payload === 'object' ? (payload.id ?? payload.Id) : payload;
      const next = { ...this.selection };
      if (key === '__master__') {
        Object.keys(next).forEach(k => { if (k !== '__master__') delete next[k]; });
        next['__master__'] = id;
        if (payload && payload.row) next['__masterRow__'] = payload.row;
      } else {
        next[key] = id;
      }
      this.$emit('update:selection', next);
      if (key !== '__master__') this.ensureGrandchildren(key);
    },
    async ensureGrandchildren(childProp) {
      const child = (this.childrenMeta || []).find(c =>
        String(c.propertyName || c.PropertyName) === childProp
      );
      if (!child) return;
      const entity = this.childViewKey(child);
      if (!entity || this.grandchildCache[childProp]) return;
      try {
        const res = await fetch(`/api/meta/${entity}/ui`);
        const api = await window.AclApi.readApi(res);
        if (api.ok && api.data) {
          const list = (api.data.children || api.data.Children || []).map(g => ({
            propertyName: g.propertyName || g.PropertyName,
            label: g.label || g.Label,
            childEntityName: g.childEntityName || g.ChildEntityName,
            viewCode: g.viewCode || g.ViewCode,
            parentField: g.parentField || g.ParentField
          }));
          this.grandchildCache = { ...this.grandchildCache, [childProp]: list };
        }
      } catch (e) {
        console.warn('[PageLayoutHost] load grandchildren failed', e);
      }
    },
    grandchildrenOf(n) {
      const all = this.grandchildCache[this.childProp(n)] || [];
      const only = n.grandchildProperty || n.GrandchildProperty;
      if (!only) return all;
      return all.filter(g =>
        String(g.propertyName || g.PropertyName) === String(only)
      );
    },
    tabChildrenFrom(n) {
      const contents = n._tabContents || [];
      const mapped = contents.map(tn => {
        if (this.contentOf(tn) === 'panel') {
          const scriptUrl = this.panelUrl(tn);
          if (!scriptUrl) return null;
          return {
            kind: 'panel',
            key: `panel:${this.panelKey(tn) || scriptUrl}`,
            label: this.panelTitle(tn) || this.panelKey(tn) || '面板',
            scriptUrl,
            panelKey: this.panelKey(tn)
          };
        }
        if (this.contentOf(tn) === 'part') {
          const viewCode = this.partViewCode(tn);
          return {
            kind: 'part',
            key: `part:${viewCode}`,
            label: this.panelTitle(tn) || viewCode,
            viewCode,
            bindField: this.partBindField(tn),
            passFields: tn.passFields || tn.PassFields || []
          };
        }
        const c = this.resolveChild(tn);
        if (!c) return null;
        const propertyName = c.propertyName || c.PropertyName;
        const filter = this.childFilterOf(tn);
        const title = tn.title || tn.Title;
        return {
          kind: 'child',
          key: filter
            ? `child:${propertyName}:${filter.field}=${filter.value}`
            : `child:${propertyName}`,
          propertyName,
          label: title || c.label || c.Label,
          childEntityName: c.childEntityName || c.ChildEntityName,
          viewCode: c.viewCode || c.ViewCode,
          parentField: c.parentField || c.ParentField,
          rowFilter: filter
        };
      }).filter(Boolean);
      return withAttachmentTab(mapped, isAttachmentsFlag(this.rootUiConfig));
    },
    prefetchChildrenOf() {
      const walk = (n) => {
        if (!n) return;
        if (this.kindOf(n) === 'content' && this.contentOf(n) === 'childrenof') {
          const prop = this.childProp(n);
          if (prop) this.ensureGrandchildren(prop);
        }
        (n.nodes || n.Nodes || []).forEach(walk);
      };
      walk(this.node);
    }
  },
  mounted() {
    this.prefetchChildrenOf();
  }
}
</script>

<style scoped>
.acl-layout-host {
  width: 100%;
  box-sizing: border-box;
}
.acl-layout-pane {
  display: flex;
  flex-direction: column;
  overflow: hidden;
}
.acl-layout-content {
  background: var(--acl-color-bg-card, #fff);
  border: 1px solid var(--acl-color-border-light, #e8e8e8);
  border-radius: var(--acl-card-border-radius, 4px);
}
.acl-layout-grandchild-fill {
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
