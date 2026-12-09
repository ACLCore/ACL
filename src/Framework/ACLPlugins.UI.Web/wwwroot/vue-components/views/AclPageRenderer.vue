<template>
  <div
    :class="['acl-generic-view', { 'is-root': !parentField }]"
    :style="rootContainerStyle"
    :data-acl-module="moduleCode"
    :data-acl-view-class="pageViewClass"
    :data-acl-entity="dataEntityName"
    :data-acl-view-code="viewCode"
    :data-acl-view-mode="viewMode">

    <!-- 1. 自定义布局树：根页且声明了 Layout 时整页由 LayoutHost 渲染 -->
    <PageLayoutHost
      v-if="useCustomLayout"
      :node="layoutNode"
      :entity-name="dataEntityName"
      :children-meta="uiConfig.children || []"
      :root-ui-config="uiConfig"
      :selection="layoutSelection"
      :master-row="masterRow || recordData"
      @update:selection="layoutSelection = $event"
      @saved="onNestedSaved" />

    <!-- 2. 详情/单据页 -->
    <PageRecordView
      v-else-if="_configLoaded && isRecordView"
      ref="activeView"
      :entity-name="dataEntityName"
      :view-code="viewCode"
      :record-id="recordId"
      :ui-config="uiConfig"
      :dict-data-cache="dictDataCache"
      :parent-field="parentField"
      :parent-id="parentId"
      :context="context"
      @row-selected="onChildRowSelected"
      @saved="$emit('saved')" />

    <!-- 3. 列表表格页 -->
    <PageListView
      v-else-if="_configLoaded"
      ref="activeView"
      :entity-name="dataEntityName"
      :view-code="viewCode"
      :ui-config="uiConfig"
      :load-rows="loadEntityRows"
      :load-selection-field="readSelectionField"
      :save-changes="saveEntityChanges"
      :execute-action="executeListAction"
      :load-filter-rows="loadEntityFilterRows"
      :export-rows="exportEntityRows"
      :open-record="openListRecord"
      :prepare-new-row="prepareListRow"
      :dict-data-cache="dictDataCache"
      :parent-field="parentField"
      :parent-id="parentId"
      :parent-entity-name="parentEntityName"
      :custom-table-id="customTableId"
      :has-child-panel="listChildren.length > 0"
      :show-children-when-unselected="showChildrenWhenUnselected"
      :row-filter="rowFilter"
      :context="context"
      @row-selected="onChildRowSelected"
      @saved="$emit('saved')"
      @request-reload="fetchConfig()">
      <template v-if="listChildren.length" #children="{ rowId, row, saved }">
        <PageChildTabs :children="listChildren" :parent-id="rowId"
          :parent-entity-name="dataEntityName" :master-row="row"
          :show-when-unselected="showChildrenWhenUnselected" @saved="saved" />
      </template>
    </PageListView>

    <!-- 4. 加载占位 -->
    <div v-else class="acl-loading-placeholder" />

    <EntityFormModal v-if="showListForm" v-model:visible="showListForm"
      :entity-name="dataEntityName" :ui-config="listFormConfig" :initial-data="listEditingRow"
      @saved="onListFormSaved" />
    <AclImportModal v-if="showListImport" v-model:visible="showListImport"
      :entity-name="dataEntityName" :domain-name="uiConfig.domainName" :view-code="viewCode" @refresh="refreshList" />


  </div>
</template>

<script>
import AclColumnFilter from '/_content/ACLPlugins.Core/vue-components/AclColumnFilter.vue';
import PageLayoutHost from './components/PageLayoutHost.vue';
import PageRecordView from './components/PageRecordView.vue';
import PageListView from './components/PageListView.vue';
import { preloadCommandModules, runCustomCommand } from './helpers/commandRunner.js';
import EntityFormModal from './EntityFormModal.vue';
import AclImportModal from './components/AclImportModal.vue';
import PageChildTabs from './components/PageChildTabs.vue';
import { loadEntityRows, loadEntitySelectionRows, saveEntityChanges, loadEntityFilterRows, exportEntityRows } from './helpers/entityListData.js';
import { resolveEditMode, EditMode, isPresentId, isNewTabContext, tabEditUrl, tabEditViewCode, withAttachmentTab, isAttachmentsFlag, isUnsavedRow, persistedRowId } from './helpers/viewPageMode.js';
import { registerAclTableFilter } from './helpers/aclTableFilter.js';

export default {
  name: 'AclPageRenderer',
  components: {
    PageLayoutHost,
    EntityFormModal,
    AclImportModal,
    PageChildTabs,
    PageRecordView,
    PageListView
  },
  props: {
    entityName: {
      type: String,
      required: true
    },
    parentId: {
      type: [Number, String],
      default: null
    },
    parentField: {
      type: String,
      default: null
    },
    parentEntityName: {
      type: String,
      default: null
    },
    customTableId: {
      type: String,
      default: null
    },
    suppressChildPanel: {
      type: Boolean,
      default: false
    },
    /** 子表等值过滤：{ field, value }，拼进 list filter */
    rowFilter: {
      type: Object,
      default: null
    },
    uiConfigOverride: {
      type: Object,
      default: null
    },
    recordId: {
      type: [Number, String],
      default: null
    },
    context: {
      type: Object,
      default: () => ({})
    }
  },
  emits: ['row-selected', 'saved'],
  data() {
    return {
      uiConfig: { properties: [], listProperties: [], detailProperties: [], queryProperties: [], children: [], isFormEdit: false },
      recordData: {},
      showListForm: false,
      listEditingRow: {},
      listEditingSourceRow: null,
      listFormConfig: {},
      showListImport: false,
      masterRow: null,
      layoutSelection: {},
      commandsReady: 0,
      dictDataCache: {},
      _configLoaded: false
    };
  },
  computed: {
    showChildrenWhenUnselected() {
      return this.uiConfig.showChildrenWhenUnselected === true || this.uiConfig.ShowChildrenWhenUnselected === true;
    },
    listChildren() {
      if (this.suppressChildPanel) return [];
      const columns = this.uiConfig.listProperties || this.uiConfig.properties || [];
      const children = (this.uiConfig.children || []).filter(child => {
        return true;
      });
      return withAttachmentTab(children, isAttachmentsFlag(this.uiConfig));
    },
    dataEntityName() {
      return this.uiConfig.entityName || this.uiConfig.EntityName || this.entityName;
    },
    viewCode() {
      return this.uiConfig.viewCode || this.uiConfig.ViewCode || this.entityName;
    },
    useCustomLayout() {
      return !this.suppressChildPanel && !this.parentField && !!this.layoutNode;
    },
    layoutNode() {
      return this.uiConfig.layout || this.uiConfig.Layout || null;
    },
    isRecordView() {
      const cfg = this.uiConfig || {};
      // Silent/IsPart：不进菜单、免进页权，不代表表单页；列表子表也可 Silent。
      // 真正的记录/内容页看 IsContentView / IsRecordView。
      if (cfg.isContentView || cfg.IsContentView || cfg.isRecordView || cfg.IsRecordView) return true;
      if (resolveEditMode(cfg) !== EditMode.Tab) return false;
      return isPresentId(this.recordId) || isNewTabContext(this.context);
    },
    rootContainerStyle() {
      return {
        height: '100%',
        minHeight: '0',
        display: 'flex',
        flexDirection: 'column'
      };
    },
    moduleCode() {
      return this.uiConfig?.moduleCode || this.uiConfig?.ModuleCode || (this.uiConfig?.moduleKey ? `ACLPlugins.${this.uiConfig.moduleKey}` : '') || '';
    },
    pageViewClass() {
      return this.uiConfig?.pageViewClass || this.uiConfig?.PageViewClass || '';
    },
    viewMode() {
      if (this.useCustomLayout) return 'Layout';
      if (this.isRecordView) return 'Record';
      return 'List';
    }
  },
  beforeMount() {
    this.registerFilterRenderer();
  },
  mounted() {
    this._onAclRefresh = () => this.$refs.activeView?.fetchData?.(true);
    document.addEventListener('acl:refresh-entity-table', this._onAclRefresh);
    this.fetchConfig();
  },
  beforeUnmount() {
    if (this._onAclRefresh) {
      document.removeEventListener('acl:refresh-entity-table', this._onAclRefresh);
    }
  },
  methods: {
    loadEntityRows,
    readSelectionField(request) {
      return loadEntitySelectionRows({...request, entity:this.dataEntityName, viewCode:this.viewCode});
    },
    saveEntityChanges,
    loadEntityFilterRows,
    exportEntityRows,
    async refreshList() { await this.$refs.activeView?.onListSaved?.(); },
    async onListFormSaved() {
      const source = this.listEditingSourceRow;
      this.listEditingSourceRow = null;
      // 弹窗已经把未保存的主行连同子表写进库，列表里那条临时行不能再留着，否则刷新会再插一条。
      if (source) this.$refs.activeView?.dropStagedRow?.(source);
      await this.refreshList();
    },
    async executeListAction(command, context) {
      if (command.builtInAction === 'ImportData' || command.code === 'Import' || command.code === 'ImportData') {
        this.showListImport = true;
        return;
      }
      return runCustomCommand(command, context);
    },
    async prepareListRow(row) {
      if (!(this.uiConfig.hasNumberRule || this.uiConfig.HasNumberRule)) return;
      if (!window.AclBillNo?.tryFill) throw new Error('单号生成脚本未加载，请刷新页面');
      const result = await window.AclBillNo.tryFill(row, this.uiConfig, this.dataEntityName);
      if (result && !result.ok) throw new Error(result.message || '单号生成失败');
    },
    async openListRecord({ row, isNew, isView, mode, viewCode, config }) {
      const unsaved = !isView && (!!isNew || isUnsavedRow(row));
      if (mode === EditMode.Dialog) {
        this.listEditingSourceRow = unsaved ? row : null;
        const initial = { ...row, isNew: unsaved, isView: !!isView };
        this.listEditingRow = initial;
        this.listFormConfig = config;
        this.showListForm = true;
        return;
      }
      if (unsaved && !isNew) throw new Error('请先保存该记录，再打开详情');
      const id = unsaved ? null : persistedRowId(row);
      if (!unsaved && !isPresentId(id)) throw new Error('无法获取该记录的 ID');
      const targetView = tabEditViewCode(config, mode === EditMode.Tab ? viewCode : '');
      if (!targetView) throw new Error('当前页面未配置独立的详情记录页');
      const title = `${isView ? '查看' : isNew ? '新增' : '修改'} - ${config.domainName || this.dataEntityName}`;
      const url = tabEditUrl(targetView, id, { title,
        ...(this.parentField && this.parentId != null ? { parentField: this.parentField, parentId: this.parentId } : {}) });
      await window.HostUI.openTab(url, title);
    },
    registerFilterRenderer() {
      registerAclTableFilter(AclColumnFilter);
    },
    async fetchConfig() {
      try {
        let raw;
        if (this.uiConfigOverride) {
          raw = this.cloneUiConfig(this.uiConfigOverride);
          delete raw.layout;
          delete raw.Layout;
        } else {
          const requestedView = this.context?.viewCode || this.context?.ViewCode || this.entityName;
          const res = await fetch(`/api/meta/${encodeURIComponent(requestedView)}/ui`);
          const api = await window.AclApi.readApi(res);
          if (!api.ok) return;
          raw = api.data || {};
        }

        if (!Array.isArray(raw.queryProperties)) {
          raw.queryProperties = [];
        }
        this.uiConfig = raw;
        await this.loadDictionaries();
        await preloadCommandModules(this.uiConfig.commands);
        this.commandsReady++;
        this._configLoaded = true;
      } catch (err) {
        console.error('Fetch UI config failed:', err);
      }
    },
    cloneUiConfig(src) {
      if (!src || typeof src !== 'object') return src;
      return JSON.parse(JSON.stringify(src));
    },
    async loadDictionaries() {
      const propsMap = new Map();
      const allProps = [
        ...(this.uiConfig.listProperties || []),
        ...(this.uiConfig.detailProperties || []),
        ...(this.uiConfig.queryProperties || []),
        ...(this.uiConfig.properties || [])
      ];
      allProps.forEach(p => {
        const name = p?.propertyName || p?.PropertyName;
        if (name && !propsMap.has(name)) {
          propsMap.set(name, p);
        }
      });

      for (const p of propsMap.values()) {
        if (p.editorType !== 'Dropdown' && p.editorType !== 'Enum' && !p.dictCode && !p.enumOptions && !p.EnumOptions) continue;

        const propName = p.propertyName || p.PropertyName;
        const camel = propName ? (propName.charAt(0).toLowerCase() + propName.slice(1)) : '';

        const inlineOpts = p.enumOptions || p.EnumOptions;
        if (inlineOpts && Array.isArray(inlineOpts) && inlineOpts.length > 0) {
          const opts = inlineOpts.map(o => ({
            label: o.label || o.Label || o.name || o.Name || o.key || o.Key || String(o.value ?? o.Value),
            value: o.value !== undefined ? o.value : o.Value,
            key: o.key || o.Key || o.name || o.Name
          }));
          this.dictDataCache[propName] = opts;
          if (camel) this.dictDataCache[camel] = opts;
          continue;
        }

        if (p.dictCode) {
          try {
            const res = await fetch(`/api/dict/get/${p.dictCode}`);
            if (res.ok) {
              const data = await res.json();
              const opts = data.map(d => ({
                label: d.label || d.Label || d.name || d.Name,
                value: d.value || d.Value || d.code || d.Code,
                key: d.key || d.Key || d.name || d.Name
              }));
              this.dictDataCache[propName] = opts;
              if (camel) this.dictDataCache[camel] = opts;
            }
          } catch (err) {
            console.warn(`Load dictionary ${p.dictCode} failed:`, err);
          }
        }
      }
    },
    onChildRowSelected(e) {
      // PageListView emits row:null when the master selection is cleared.
      // Child row events do not carry `row`, so they must not replace the master.
      if (e && Object.prototype.hasOwnProperty.call(e, 'row')) {
        this.masterRow = e.row || null;
        this.recordData = e.row || {};
      }
      this.$emit('row-selected', e);
    },
    onNestedSaved() {
      this.$emit('saved');
    }
  }
};
</script>

<style scoped>
.acl-loading-placeholder {
  flex: 1 1 0;
  min-height: 0;
}

.acl-generic-view {
  width: 100%;
  flex: 1;
  box-sizing: border-box;
  background-color: var(--acl-color-bg-page, #f5f7fa);
}

.acl-card {
  background-color: var(--acl-color-bg-card, #ffffff);
  box-shadow: none;
}
</style>
