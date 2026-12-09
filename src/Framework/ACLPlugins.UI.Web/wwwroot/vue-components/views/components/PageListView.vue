<template>
  <div class="acl-list-view" :style="{ height: '100%', minHeight: '0', display: 'flex', flexDirection: 'column', '--acl-list-row-height': listRowHeight + 'px' }">
    <div class="acl-list-shell" :class="{ 'has-filter-tree': !!filterTreeMeta }" :style="{ flex: showDefaultChildren ? `0 0 ${topPanePercent}%` : '1 1 0' }">
      <aside v-if="filterTreeMeta && !parentField" class="acl-filter-tree">
        <div class="acl-filter-tree-title">{{ filterTreeTitle }}</div>
        <input
          v-model="treeKeyword"
          class="acl-filter-tree-search"
          :placeholder="t('搜索')" />
        <button type="button" class="acl-filter-tree-node" :class="{ 'is-active': treeSelectedId == null }" @click="selectTreeNode(null)">{{ t('全部') }}</button>
        <div class="acl-filter-tree-scroll">
          <button
            v-for="row in visibleTreeRows"
            :key="row.id"
            type="button"
            class="acl-filter-tree-node"
            :class="{ 'is-active': treeSelectedId === row.id, 'is-disabled': row.disabled }"
            :style="{ paddingLeft: (12 + row.depth * 14) + 'px' }"
            :disabled="row.disabled"
            @click="selectTreeNode(row)">
            {{ row.label }}
          </button>
        </div>
      </aside>
      <div class="acl-list-main">
    <!-- Top Generic Query Bar（子表默认已由 parentId 过滤，不显示查询栏；子表页声明 ShowQueryInChildTab 时显示） -->
    <PageQueryBar
      v-if="!parentField || showQueryInChildTab"
      :query-properties="uiConfig.queryProperties"
      :query-params="queryParams"
      :dict-cache="dictDataCache"
      :column-definitions="uiConfig.queryColumnDefinitions"
      @search="doSearch"
      @reset="resetQuery" />

    <div v-if="loadError" role="alert" class="acl-list-error">{{ loadError }}</div>

    <!-- Shared list editor -->
    <div class="acl-card" :style="{ flex: '1 1 0', minHeight: '0', overflow: 'hidden', display: 'flex', flexDirection: 'column' }">
      <AclTable 
        :key="'main-table-' + tableEpoch"
        ref="mainTable"
        :data="displayRows" 
        :loading="isLoading"
        :columns="visibleColumns"
        :show-seq="showSeqColumn"
        :show-checkbox="showCheckboxColumn"
        :row-drag="allowRowDrag"
        :tree-config="treeConfig"
        :schema-editable="true"
        :can-edit-row="isRowEditable"
        :dict-cache="dictDataCache"
        :entity-name="entityName"
        :selected-id="selectedRowId"
        key-field="id"
        keep-source
        :edit-rules="null"
        :edit-config="inlineEditConfig"
        :row-height="listRowHeight"
        :row-config="tableRowConfig"
        :header-row-config="tableHeaderRowConfig"
        :row-style="resolveRowStyle"
        :cell-style-resolver="resolveCellStyle"
        @current-change="onRowSelected"
        @cell-click="onCellClick"
        @cell-dblclick="onCellDblclick"
        :load-selection-field="loadSelectionField"
        @edit-actived="handleEditActived"
        :sort-config="tableSortConfig"
        :filter-config="tableFilterConfig"
        @column-resizable-change="onColumnConfigChange"
        @sort-change="onSortChange"
        @filter-change="onFilterChange"
        @cell-change="onAclTableCellChange"
        @selection-change="onAclTableSelectionChange"
        @row-dragend="onRowDragEnd"
        :server-total="footerTotal"
        :server-total-capped="totalCapped"
        :page-index="currentPage"
        :page-size="pageSize"
        :show-pager="treeGridShowPager"
        @page-change="onPageChange"
        @open-column-settings="showColumnSettingsModal = true"
        @pin-column="handlePinColumn"
        @hide-column="handleHideColumn"
        @reset-table-config="resetTableConfig">
        <template #toolbar>
          <PageToolbar
            :domain-name="uiConfig.domainName"
            :entity-name="uiConfig.entityName"
            :parent-field="parentField"
            :commands="uiConfig.commands"
            :command-groups="uiConfig.commandGroups"
            :is-command-disabled="isCommandDisabled"
            :get-icon-class="getIconClass"
            :selected-row-id="selectedRowId"
            :selected-rows="selectedRows"
            :exporting="exporting"
            :pending-change-count="getPendingChangeCount()"
            @execute-command="executeCommand"
            @export-data="handleExport"
            @cancel-export="cancelExport" />
        </template>


      </AclTable>
    </div>
      </div>
    </div>

    <!-- Drag Resizer -->
    <PageResizer v-if="showDefaultChildren" @update-height="topPanePercent = $event" />

    <div v-if="childPanelVisible" ref="childPanel" :inert="changingSelection" style="display: contents">
      <slot name="children" :row-id="selectedRowId" :row="currentRow" :saved="onListSaved"></slot>
    </div>

    <!-- Fluent UI 自定义列设置弹窗 -->
    <AclColumnSettingsModal
      v-model:visible="showColumnSettingsModal"
      :columns="allTableColumns"
      @apply="handleApplyColumnSettings"
      @reset="resetTableConfig" />


  </div>
</template>

<script>
import { registerPendingChanges, confirmLeave } from '../../helpers/pendingChanges.js';
import AclTable from '/_content/ACLPlugins.Core/vue-components/AclTable.vue';

import PageQueryBar from './PageQueryBar.vue';
import PageToolbar from './PageToolbar.vue';
import PageResizer from './PageResizer.vue';
import AclColumnSettingsModal from './AclColumnSettingsModal.vue';
import { EditMode, resolveEditMode, isPresentId, persistedRowId, isUnsavedRow, entityIdEq, prepareEntityPayload, newRowPositionOf, sortOrderForInsertedRow } from '../helpers/viewPageMode.js';
import { preloadCommandModules, isCommandDisabled, getIconClass, exportModeOf } from '../helpers/commandRunner.js';
import { fetchTableConfig, saveTableConfig, resetTableConfig } from '../helpers/tableConfigHelper.js';
import { getRowValue, buildRow, collectSelectionAliases, readColumnFilters } from '../helpers/columnSchema.js';
import { clearDependentSelections, writeSelectionField } from '../../helpers/selectionDependencies.js';
import { applyTreeRowDrop } from '../helpers/treeReorder.js';
import { parseCssText, evalRowExpression, resolveRowStyle, resolveCellStyle } from '../helpers/styleRuleEvaluator.js';
import { quoteFilterValue, hasQueryValue, appendColumnFilters, appendPageScopedFilters, appendQueryPropertyFilters } from '../helpers/filterExpression.js';

export default {
  name: 'PageListView',
  components: {
    AclTable,
    PageQueryBar,
    PageToolbar,
    PageResizer,
    AclColumnSettingsModal,
  },
  props: {
    // Both entity and custom pages explicitly provide their transport.
    loadRows: { type: Function, required: true },
    saveChanges: { type: Function, required: true },
    executeAction: { type: Function, required: true },
    loadFilterRows: { type: Function, default: null },
    exportRows: { type: Function, default: null },
    openRecord: { type: Function, default: null },
    loadSelectionField: { type: Function, default: null },
    prepareNewRow: { type: Function, default: null },
    createRow: { type: Function, default: () => ({}) },
    canEditRow: { type: Function, default: () => true },
    entityName: {
      type: String,
      required: true
    },
    viewCode: {
      type: String,
      default: null
    },
    uiConfig: {
      type: Object,
      required: true
    },
    dictDataCache: {
      type: Object,
      default: () => ({})
    },
    parentField: {
      type: String,
      default: null
    },
    parentId: {
      type: [Number, String],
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
    hasChildPanel: {
      type: Boolean,
      default: false
    },
    showChildrenWhenUnselected: {
      type: Boolean,
      default: false
    },
    rowFilter: {
      type: Object,
      default: null
    },
    context: {
      type: Object,
      default: () => ({})
    }
  },
  emits: ['row-selected', 'saved', 'request-reload'],
  data() {
    return {
      tableData: [],
      isLoading: false,
      exporting: false,
      isSaving: false,
      saveCommitted: false,
      loadGeneration: 0,
      loadError: '',
      currentPage: 1,
      pageSize: 25,
      total: 0,
      totalCapped: false,
      // 未保存的改动都记在 Vue 这边，不放在 vxe 内部：新行带 isNew 混在 tableData 里，
      // 待删的已有行记在这里。这样列重建、翻页、排序都不会把它们冲掉。
      removedRows: [],
      sortField: null,
      sortOrder: null,
      columnFilters: {},
      selectedRowId: null,
      currentRow: null,
      changingSelection: false,
      selectedRows: [],
      isAllChecked: false,
      queryParams: {},
      childCacheMap: {},
      // 用户的列偏好（宽度/显隐/固定/顺序），按属性名存。元数据保持只读，渲染时才合。
      columnPrefs: {},
      tableEpoch: 0,
      manuallyUpdatedRows: new Map(),
      showColumnSettingsModal: false,
      topPanePercent: 60,
      commandsReady: 0,
      rowChangeHandlers: [],
      EditMode,
      tableRowConfig: { isCurrent: true, isHover: true },
      tableHeaderRowConfig: { height: 26 },
      treeSelectedId: null,
      treeKeyword: '',
      treeRows: []
    };
  },
  computed: {
    tableFilterConfig() { return { remote: this.uiConfig.isServerPaging !== false }; },
    /** 尚未保存的新行（混在 tableData 里，靠 isNew 认）。 */
    stagedRows() {
      return this.tableData.filter(r => r && (r.isNew || r._isNew));
    },
    removedIds() {
      return new Set(
        this.removedRows
          .map(r => r && (r.id ?? r.Id))
          .filter(id => id != null)
          .map(id => String(id))
      );
    },
    /**
     * 交给表格渲染的行：待删的已有行先藏起来，保存时才真正提交删除。
     * 必须遍历后返回新数组：vxe 只监听 data 引用和 data.length，
     * 拖拽重排这种长度不变、引用不变的改动它跟不上，换引用才会重载。
     */
    displayRows() {
      const removed = this.removedIds;
      return this.tableData.filter(r => {
        if (!r) return false;
        const id = r.id ?? r.Id;
        return id == null || !removed.has(String(id));
      });
    },
    /** 页脚条数：服务端条数加未保存新增、减未保存删除；服务端不分页（负值）时原样返回。 */
    footerTotal() {
      const t = Number(this.total);
      if (!(t >= 0)) return this.total;
      return Math.max(0, t + this.stagedRows.length - this.removedIds.size);
    },
    /** 视图声明的 Lookup 回填映射，建新行时用来对齐列名和目录字段名。 */
    selectionAliases() {
      return collectSelectionAliases(
        this.uiConfig.listProperties || this.uiConfig.properties,
        this.effectiveDetailProperties
      );
    },
    /** 视图没单独声明表单字段时，用列表字段兜底（去掉审计字段）。 */
    effectiveDetailProperties() {
      const declared = this.uiConfig.detailProperties;
      if (declared && declared.length > 0) return declared;
      const auditNames = new Set(['createdby', 'createdat', 'updatedby', 'updatedat', 'isdeleted', 'deletedat', 'deletedby']);
      const source = this.uiConfig.listProperties || this.uiConfig.properties || [];
      return source.filter(p => !auditNames.has((p.propertyName || '').toLowerCase()));
    },
    /** 给表单弹窗的配置：带上兜底后的表单字段，不改动上游的 uiConfig。 */
    formUiConfig() {
      return { ...this.uiConfig, detailProperties: this.effectiveDetailProperties };
    },
    resolvedEditMode() {
      return resolveEditMode(this.uiConfig);
    },
    dataEntityName() {
      return this.uiConfig.entityName || this.entityName;
    },
    effectiveViewCode() {
      return this.viewCode || this.uiConfig.viewCode || this.entityName;
    },
    tableSortConfig() {
      const isServer = this.uiConfig?.isServerSort;
      if (typeof isServer === 'boolean') {
        return { remote: isServer, trigger: 'cell' };
      }
      const isServerPaging = this.total >= 0 && this.uiConfig?.isServerPaging !== false;
      return { remote: isServerPaging, trigger: 'cell' };
    },
    tableId() {
      if (this.customTableId) {
        return this.customTableId.toLowerCase();
      }
      if (this.parentEntityName && this.parentField) {
        return `${this.parentEntityName}_${this.entityName}_${this.parentField}`.toLowerCase();
      }
      if (this.parentField) {
        return `${this.entityName}_child_${this.parentField}`.toLowerCase();
      }
      return `${this.entityName}_main_grid`.toLowerCase();
    },
    // 父记录为空时不为子表预留高度，主表恢复全高。
    hasMasterSelection() { return isPresentId(this.selectedRowId); },
    childPanelVisible() { return this.hasChildPanel && (this.hasMasterSelection || this.showChildrenWhenUnselected); },
    showDefaultChildren() { return this.childPanelVisible; },
    /** 服务端给的列定义，只读。用户的列偏好不写回这里，在 allTableColumns 里合。 */
    baseColumns() {
      if (this.uiConfig.listProperties && this.uiConfig.listProperties.length > 0) {
        return this.uiConfig.listProperties;
      }
      if (this.uiConfig.properties && this.uiConfig.properties.length > 0) {
        return this.uiConfig.properties.filter(p => p.visibility === undefined || p.visibility === null || p.visibility === 1 || p.visibility === 3);
      }
      return [];
    },
    /** 服务端列定义 + 用户列偏好（宽度/显隐/固定/顺序），按顺序排好后交给表格。 */
    allTableColumns() {
      const merged = this.baseColumns.map((p, index) => {
        const name = p.propertyName || '';
        const pref = this.columnPrefs[name];
        const col = { ...p };
        col.order = index;
        if (pref) {
          if (pref.width !== undefined) col.width = pref.width;
          if (pref.visible !== undefined) col.visible = pref.visible;
          if (pref.fixed !== undefined) col.fixed = pref.fixed;
          if (pref.order !== undefined) col.order = pref.order;
        }
        return col;
      });
      merged.sort((a, b) => (a.order ?? 0) - (b.order ?? 0));
      return merged;
    },
    isTreeGrid() {
      return Boolean(this.uiConfig?.treeGrid?.enabled);
    },
    resolvedTreeGridMeta() {
      return this.uiConfig?.treeGrid || null;
    },
    treeConfig() {
      if (!this.isTreeGrid) return null;
      const meta = this.resolvedTreeGridMeta || {};
      const showLine = (meta.showLine ?? meta.line) !== false;
      return {
        transform: meta.transform ?? true,
        rowField: meta.rowField ?? 'id',
        parentField: meta.parentField ?? 'parentId',
        childrenField: meta.childrenField ?? 'children',
        rootParentValue: meta.rootParentValue ?? '0',
        expandAll: !!meta.expandAll,
        showLine,
        indent: meta.indent ?? 16,
        accordion: !!meta.accordion,
        reserve: meta.reserve !== false
      };
    },
    /** 树表默认关分页；非树表保持 AclTable 默认（true） */
    treeGridShowPager() {
      if (!this.isTreeGrid) return true;
      return !!this.resolvedTreeGridMeta?.showPager;
    },
    visibleColumns() {
      const cols = this.allTableColumns.filter(c => {
        if (c.visible === false) return false;
        if (this.parentField) {
          const name = c.propertyName || '';
          if (name && name.toLowerCase() === String(this.parentField).toLowerCase()) {
            return false;
          }
        }
        return true;
      });
      if (!this.isTreeGrid) return cols;
      // 默认有序号列时，展开三角由 AclTable 挂在最左侧 seq，业务列无需再标 treeNode
      if (this.showSeqColumn) {
        return cols.map(c => {
          if (!(c.treeNode || c.isTreeNode)) return c;
          const next = { ...c };
          delete next.treeNode;
          delete next.isTreeNode;
          return next;
        });
      }
      const meta = this.resolvedTreeGridMeta || {};
      const treeNodeProp = (meta.treeNodeProperty || '').toLowerCase();
      let marked = false;
      const withTree = cols.map(c => {
        const name = (c.propertyName || '').toLowerCase();
        const explicit = !!(c.treeNode || c.isTreeNode) || (!!treeNodeProp && name === treeNodeProp);
        if (explicit) {
          marked = true;
          return { ...c, treeNode: true };
        }
        return { ...c };
      });
      if (marked) return withTree;
      const fallbackIdx = withTree.findIndex(c => {
        const kind = String(c.template || c.editorType || '').toLowerCase();
        const type = String(c.type || '').toLowerCase();
        if (type === 'seq') return false;
        if (kind === 'actions') return false;
        return !!(c.propertyName || c.field);
      });
      if (fallbackIdx >= 0) {
        withTree[fallbackIdx] = { ...withTree[fallbackIdx], treeNode: true };
      }
      return withTree;
    },
    showQueryInChildTab() {
      return !!this.uiConfig?.showQueryInChildTab;
    },
    showSeqColumn() {
      return this.uiConfig?.showSeq !== false;
    },
    showCheckboxColumn() {
      // 未配置时默认不显示；只有显式 true 才出勾选列
      return this.uiConfig?.showCheckbox === true;
    },
    allowRowDrag() {
      return !!this.uiConfig?.allowRowDrag;
    },
    listRowHeight() {
      const n = Number(this.uiConfig?.listRowHeight);
      return Number.isFinite(n) && n > 0 ? n : 28;
    },
    inlineEditConfig() {
      if (this.resolvedEditMode !== EditMode.Inline) return null;
      return {
        trigger: 'dblclick',
        mode: 'cell',
        showStatus: true,
        showIcon: false,
        beforeEditMethod: this.activeCellMethod
      };
    },
    filterTreeMeta() {
      return this.uiConfig?.filterTree || null;
    },
    filterTreeTitle() {
      return this.filterTreeMeta?.title || '';
    },
    visibleTreeRows() {
      const kw = (this.treeKeyword || '').trim().toLowerCase();
      if (!kw) return this.treeRows;
      return this.treeRows.filter(r => (r.label || '').toLowerCase().includes(kw) || (r.code || '').toLowerCase().includes(kw));
    }
  },
  watch: {
    parentId(newVal) {
      this.loadGeneration++;
      this.isLoading = false;
      // 换了主记录，上一条的未保存改动不能跟过来，否则会写到别的父键上
      this.discardPendingChanges();
      if (isPresentId(newVal)) {
        this.fetchData(true);
      } else {
        this.tableData = [];
        this.total = 0;
        this.totalCapped = false;
      }
    },
    context: {
      deep: true,
      handler(next, prev) {
        if (JSON.stringify(next || {}) === JSON.stringify(prev || {})) return;
        this.fetchData(true);
      }
    },
    uiConfig(next, previous) {
      if (next.listProperties === previous?.listProperties) return;
      this.fetchTableConfig();
      this.loadClientScripts().then(() => this.fetchData(true));
    }
  },
  async mounted() {
    if (typeof this.loadRows !== 'function' || typeof this.saveChanges !== 'function' || typeof this.executeAction !== 'function')
      throw new Error('PageListView 必须提供查询、提交和动作执行方法');
    if (this.resolvedEditMode !== EditMode.Inline && !this.openRecord)
      throw new Error('非行内编辑必须提供 openRecord');
    if (this.uiConfig.commands?.some(cmd => exportModeOf(cmd)) && !this.exportRows)
      throw new Error('导出命令必须提供 exportRows');
    this.unregisterPending = registerPendingChanges({ element: this.$el,
      hasChanges: () => this.hasPendingChanges(), isSaving: () => this.isSavePending(),
      discard: () => this.discardEdits() });
    await this.fetchTableConfig();
    this.applyTreeGridPageSize();
    await preloadCommandModules(this.uiConfig?.commands);
    await this.loadClientScripts();
    await this.loadFilterTree();
    if (this.shouldFetchData()) {
      await this.fetchData();
    }
    this.commandsReady++;
  },
  beforeUnmount() { this.loadGeneration++; this.unregisterPending?.(); this.isUnmounted = true; this.exportController?.abort(); },
  methods: {
    getIconClass(builtInAction) {
      return getIconClass(builtInAction);
    },
    getRowValue(row, propName) {
      return getRowValue(row, propName);
    },
    selectTreeNode(row) {
      return this.fetchData(true, { treeSelectedId: row ? row.id : null, currentPage: 1 });
    },
    async onListSaved() {
      await this.loadFilterTree();
      await this.fetchData(true);
    },
    /** 弹窗已把这条未保存行写入数据库时，从表格里拿掉，避免刷新后再追加一份。 */
    dropStagedRow(row) {
      if (!row) return;
      const idx = this.tableData.indexOf(row);
      if (idx >= 0) this.tableData.splice(idx, 1);
    },
    async loadFilterTree() {
      const meta = this.filterTreeMeta;
      if (!meta || this.parentField) { this.treeRows = []; return; }
      if (!this.loadFilterRows) throw new Error('筛选树必须提供 loadFilterRows');
      try {
        const rows = await this.loadFilterRows(meta);
        if (!Array.isArray(rows)) throw new Error('loadFilterRows 必须返回树节点数组');
        this.treeRows = rows;
      } catch (error) {
        this.loadError = error.message || '筛选树加载失败';
        throw error;
      }
    },
    async loadClientScripts() {
      const scripts = this.uiConfig?.clientScripts || [];
      this.rowChangeHandlers = [];
      if (!Array.isArray(scripts) || scripts.length === 0) return;
      const dynamicImport = new Function('url', 'return import(url)');
      for (const raw of scripts) {
        if (!raw) continue;
        const url = String(raw).includes('?') ? String(raw) : `${raw}?t=${Date.now()}`;
        try {
          const mod = await dynamicImport(url);
          if (typeof mod.onCellChange === 'function') {
            this.rowChangeHandlers.push(mod.onCellChange);
          }
        } catch (err) {
          console.warn('[PageListView] Failed to load client script', raw, err);
        }
      }
    },
    runRowChangeHandlers(row, field, oldValue) {
      if (!row || !Array.isArray(this.rowChangeHandlers) || this.rowChangeHandlers.length === 0) return;
      for (const fn of this.rowChangeHandlers) {
        try {
          fn({ row, field, oldValue, rows: this.tableData });
        } catch (err) {
          console.warn('[PageListView] onCellChange failed', err);
        }
      }
    },
    onAclTableCellChange({ field, row, oldValue, changes }) {
      if (!row) return;
      const edits = changes || [{field, oldValue, value:this.getRowValue(row, field)}];
      const changed = edits.filter(edit => JSON.stringify(edit.value) !== JSON.stringify(edit.oldValue));
      const properties = [...(this.uiConfig?.listProperties || []), ...(this.formUiConfig?.detailProperties || [])];
      for (const edit of changed) clearDependentSelections(row, properties, edit.field);
      // Reapply the complete selection after clearing dependent values, then run row handlers.
      if (changes) for (const edit of edits) writeSelectionField(row, edit.field, edit.value);
      this.applyRowComputedFields(row, changes ? null : field);
      for (const edit of changed) this.runRowChangeHandlers(row, edit.field, edit.oldValue);
      if (!row.isNew && !row._isNew) {
        this.manuallyUpdatedRows.set(String(row.id ?? row.Id), row);
        row._isDirty = true;
      }
    },
    /** 行内编辑后，按 uiConfig.computedFields 重算只读计算列（如标液消耗量） */
    applyRowComputedFields(row, changedField) {
      const fields = this.uiConfig?.computedFields || [];
      if (!Array.isArray(fields) || fields.length === 0) return;
      if (!window.AclUiRules?.applyComputedFields) return;

      const changed = changedField == null ? '' : String(changedField);
      const relevant = !changed
        ? fields
        : fields.filter(f => {
            const deps = f.dependsOn || [];
            if (!Array.isArray(deps) || deps.length === 0) return true;
            const c = changed.toLowerCase();
            return deps.some(d => String(d).toLowerCase() === c);
          });
      if (relevant.length === 0) return;

      window.AclUiRules.applyComputedFields(relevant, row, {
        isNew: !!(row.isNew || row._isNew)
      });
    },
    applyTableComputedFields(rows) {
      if (!Array.isArray(rows) || rows.length === 0) return;
      rows.forEach(row => {
        this.applyRowComputedFields(row, null);
      });
    },
    onAclTableSelectionChange({ rows, isAllChecked }) {
      this.selectedRows = rows || [];
      this.isAllChecked = !!isAllChecked;
    },
    onRowDragEnd(payload) {
      const rows = payload && (payload.rows || payload);
      if (!this.allowRowDrag || !Array.isArray(rows)) return;
      if (this.isTreeGrid) {
        this.applyTreeRowDragEnd(payload || { rows });
        return;
      }
      if (typeof this.total === 'number' && this.total > rows.length) {
        this.$toast?.warning('分页列表无法调整全局顺序，请先加载全部数据');
        return;
      }
      rows.forEach((row, i) => {
        if (!row) return;
        row.sortOrder = i + 1;
        row.SortOrder = i + 1;
        if (!row.isNew && !row._isNew) {
          this.manuallyUpdatedRows.set(String(row.id ?? row.Id), row);
          row._isDirty = true;
        }
      });
      // rows 是表格当前看到的顺序，待删的已有行不在里面，补回去以保住删除记录
      const shown = new Set(rows);
      const hidden = this.tableData.filter(r => !shown.has(r));
      this.tableData.splice(0, this.tableData.length, ...rows, ...hidden);
    },
    /**
     * TreeGrid 拖拽：按 drop 目标结算 ParentId（子级 / 平级），同步 Pascal/camel，
     * 按同级可视顺序重写 SortOrder，并按树深度即时重算 Level（避免拖完仍显示旧层级序列）。
     * Level 只刷新展示，不标脏：保存时 BusinessRules 会 RewriteDescendantPaths / 重算 Level；
     * 若把整棵子树 Level 标脏，批量子项会带着旧 ETag，与规则侧写撞车，误报「其他用户已修改」。
     */
    applyTreeRowDragEnd({ rows, dragRow, newRow, dragPos, dragToChild }) {
      const { reloadTree } = applyTreeRowDrop({
        rows,
        tableData: this.tableData || [],
        dragRow,
        newRow,
        dragPos,
        dragToChild,
        treeConfig: this.treeConfig || {},
        markDirty: (row) => {
          if (!row || row.isNew || row._isNew) return;
          this.manuallyUpdatedRows.set(String(row.id ?? row.Id), row);
          row._isDirty = true;
        }
      });

      if (reloadTree) {
        const list = this.tableData || [];
        this.$nextTick(() => {
          const $table = this.$refs.mainTable?.$refs?.vxeTableRef;
          if (!$table) return;
          if (typeof $table.loadData === 'function') $table.loadData(list);
          if (typeof $table.setAllTreeExpand === 'function') $table.setAllTreeExpand(true);
        });
      }
    },
    resolveRowStyle({ row }) {
      return resolveRowStyle(this.uiConfig?.rowStyleRules || [], row);
    },
    /** 列 StyleWhen → 单元格样式（仅命中列） */
    resolveCellStyle({ row, field }) {
      return resolveCellStyle(this.visibleColumns, row, field);
    },
    evalRowExpression(expression, row) {
      return evalRowExpression(expression, row, (r, name) => this.getRowValue(r, name));
    },
    parseCssText(cssText) {
      return parseCssText(cssText);
    },
    async fetchTableConfig() {
      const savedConfig = await fetchTableConfig(this.tableId);
      if (!savedConfig || !savedConfig.columns) return;

      const prefs = {};
      savedConfig.columns.forEach(c => {
        if (!c || !c.field) return;
        const pref = {};
        if (c.width) pref.width = c.width;
        if (c.visible !== undefined) pref.visible = c.visible;
        if (c.fixed !== undefined) pref.fixed = c.fixed;
        if (c.order !== undefined) pref.order = c.order;
        prefs[c.field] = pref;
      });
      this.columnPrefs = prefs;
      this.tableEpoch++;
    },
    /** 改列偏好都走这里：只动这一份状态，元数据不碰。 */
    setColumnPref(field, patch) {
      if (!field) return;
      this.columnPrefs = {
        ...this.columnPrefs,
        [field]: { ...(this.columnPrefs[field] || {}), ...patch }
      };
    },
    async onColumnConfigChange() {
      const $table = this.$refs.mainTable?.$refs?.vxeTableRef;
      if (!$table) return;

      const columns = $table.getColumns();
      columns.forEach((col, index) => {
        const field = col.property || col.field;
        if (!field) return;
        this.setColumnPref(field, {
          width: col.renderWidth || col.width || col.resizeWidth,
          visible: col.visible !== false,
          fixed: col.fixed || null,
          order: index
        });
      });

      await this.persistCurrentTableConfig();
    },
    async handlePinColumn({ field, fixed }) {
      if (!this.allTableColumns.some(c => c.propertyName === field)) return;
      this.setColumnPref(field, { fixed });
      this.tableEpoch++;
      await this.persistCurrentTableConfig();
      this.$toast?.success(fixed ? `已固定列 (${fixed === 'left' ? '左侧' : '右侧'})` : '已取消固定');
    },
    async handleHideColumn({ field }) {
      const col = this.allTableColumns.find(c => c.propertyName === field);
      if (!col) return;
      this.setColumnPref(field, { visible: false });
      this.tableEpoch++;
      await this.persistCurrentTableConfig();
      this.$toast?.success(`已隐藏列 (${col.label || col.propertyName})`);
    },
    async handleApplyColumnSettings(columns) {
      const prefs = { ...this.columnPrefs };
      columns.forEach((c, i) => {
        if (!c || !c.propertyName) return;
        prefs[c.propertyName] = {
          ...(prefs[c.propertyName] || {}),
          visible: c.visible,
          fixed: c.fixed,
          order: i
        };
      });
      this.columnPrefs = prefs;
      this.tableEpoch++;
      await this.persistCurrentTableConfig();
      this.$toast?.success('表格列配置已应用并保存');
    },
    async persistCurrentTableConfig() {
      const config = this.allTableColumns.map((col, index) => ({
        field: col.propertyName,
        width: col.width,
        visible: col.visible !== false,
        fixed: col.fixed || (col.isFixedColumn ? 'left' : null),
        order: col.order !== undefined ? col.order : index
      }));
      await saveTableConfig(this.tableId, { tableId: this.tableId, columns: config });
    },
    async resetTableConfig() {
      const ok = await resetTableConfig(this.tableId);
      if (ok) {
        this.columnPrefs = {};
        this.tableEpoch++;
        this.$toast?.success('视图配置已重置');
        this.$emit('request-reload');
      }
    },
    async onSortChange(params) {
      if (this.restoringQueryControls) return;
      const sortField = params.order ? (params.field || params.property) : null;
      const sortOrder = params.order || null;
      if (this.tableSortConfig?.remote) {
        if (!await this.fetchData(true, { sortField, sortOrder, currentPage: 1 }))
          await this.restoreQueryControls();
      } else { this.sortField = sortField; this.sortOrder = sortOrder; }
    },
    async onFilterChange(params) {
      if (this.restoringQueryControls) return;
      const $table = this.$refs.mainTable?.$refs?.vxeTableRef;
      const map = readColumnFilters($table,params);
      if (this.tableFilterConfig.remote) {
        if (!await this.fetchData(true, { columnFilters: map, currentPage: 1 }))
          await this.restoreQueryControls();
      } else { this.columnFilters = map; this.currentPage = 1; }
    },
    buildOrderBy() {
      if (!this.sortField || !this.sortOrder) return '';
      return `${this.sortField} ${this.sortOrder}`;
    },
    quoteFilterValue(val) {
      return quoteFilterValue(val);
    },
    appendColumnFilters(filterParts) {
      appendColumnFilters(filterParts, this.columnFilters);
    },
    hasQueryValue(val) {
      return hasQueryValue(val);
    },
    appendPageScopedFilters(filterParts) {
      appendPageScopedFilters(filterParts, {
        search: typeof window !== 'undefined' ? window.location.search : '',
        filterTreeMeta: this.filterTreeMeta,
        uiConfig: this.uiConfig,
        treeSelectedId: this.treeSelectedId
      });
    },
    appendQueryPropertyFilters(filterParts) {
      appendQueryPropertyFilters(filterParts, this.queryParams, this.uiConfig?.queryProperties);
    },
    resetQuery() {
      return this.fetchData(true, { queryParams: {}, currentPage: 1, childCacheMap: {} });
    },
    doSearch() {
      return this.fetchData(true, { currentPage: 1, childCacheMap: {} });
    },
    resolveCurrentRow() {
      if (this.selectedRowId == null || this.selectedRowId === '') return null;
      const sid = String(this.selectedRowId);
      return this.tableData.find((r) => String(r.id ?? r.Id) === sid) ?? null;
    },
    getCommandContext() {
      return {
        parentField: this.parentField,
        parentId: this.parentId,
        selectedRowId: this.selectedRowId,
        selectedRows: this.selectedRows,
        currentRow: this.currentRow,
        entityName: this.dataEntityName,
        viewCode: this.effectiveViewCode,
        pageCode: this.uiConfig.pageCode || '',
        view: this.uiConfig,
        context: this.context,
        domainName: this.uiConfig.domainName || '',
        refresh: async (force) => {
          await this.fetchData(force !== false);
          this.$emit('saved');
        },
        // 子表的「从目录多选添加」只往表格里插新行，和手工新增一样等点「保存」才提交。
        stagedKeys: this.parentField ? (keyField) => this.stagedKeysOf(keyField) : undefined,
        stageRows: this.parentField ? (keyField, picks) => this.stageRows(keyField, picks) : undefined,
        // 命令已经把暂存行写进库后，刷新前先拿掉，否则 setServerRows 会把未保存行拼回去，看起来像多出一条。
        consumeStagedKeys: this.parentField
          ? (keyField, keys) => this.consumeStagedKeys(keyField, keys)
          : undefined,
        $toast: this.$toast,
        $dialog: this.$dialog
      };
    },
    currentGridRows() {
      const $table = this.$refs.mainTable?.$refs?.vxeTableRef;
      const full = $table?.getTableData ? $table.getTableData().fullData : null;
      return Array.isArray(full) ? full : (this.tableData || []);
    },
    stagedKeysOf(keyField) {
      return this.currentGridRows()
        .map(row => this.getRowValue(row, keyField))
        .filter(v => v != null && String(v).trim() !== '')
        .map(v => String(v).trim());
    },
    async stageRows(keyField, picks) {
      if (!picks || picks.length === 0) return;
      const records = picks.map(({ key, source }) => this.buildStagedRow({
        source,
        keyField,
        keyValue: key
      }));
      this.tableData.push(...records);
      this.$toast?.success(`已加入 ${records.length} 项，点「保存」后生效`);
    },
    consumeStagedKeys(keyField, keys) {
      if (!keyField || !keys || keys.length === 0) return;
      const drop = new Set(keys.map(k => String(k).trim()).filter(Boolean));
      if (drop.size === 0) return;
      this.tableData = this.tableData.filter(row => {
        if (!row || !(row.isNew || row._isNew)) return true;
        const v = this.getRowValue(row, keyField);
        if (v == null || String(v).trim() === '') return true;
        return !drop.has(String(v).trim());
      });
    },
    /** 新行统一从这里出：列定义 + 父键 + 视图声明的回填别名。 */
    buildStagedRow({ source = null, keyField = '', keyValue, extraFields = null } = {}) {
      const props = this.uiConfig.listProperties || this.uiConfig.properties || [];
      const extra = { ...(extraFields || {}) };
      // 主从子表外键（与树父级字段严格隔离）
      if (this.parentField && isPresentId(this.parentId)) extra[this.parentField] = this.parentId;
      // 树形表格：选中节点作为新建行的树父级（用 treeConfig.parentField，禁止复用 this.parentField）
      if (this.isTreeGrid && this.selectedRowId && this.treeConfig) {
        const pField = this.treeConfig.parentField || 'parentId';
        if (!Object.prototype.hasOwnProperty.call(extra, pField)) {
          extra[pField] = this.selectedRowId;
        }
      }
      return buildRow(props, {
        source,
        keyField,
        keyValue,
        extraFields: extra,
        aliases: this.selectionAliases
      });
    },
    applyTreeGridPageSize() {
      if (!this.isTreeGrid) return;
      const meta = this.resolvedTreeGridMeta || {};
      const size = Number(meta.treePageSize ?? 5000);
      if (Number.isFinite(size) && size > 0) {
        this.pageSize = size;
      }
    },
    /**
     * 保存前：树根 parent 字段若为 null/undefined，还原为 RootParentValue（默认 0）。
     * 与 AclTable transform 入表归一成对，避免根行脏写把 parentId=null 打到后端。
     */
    restoreTreeRootParentForSave(rec) {
      if (!rec || !this.isTreeGrid || !this.treeConfig) return;
      const transform = this.treeConfig.transform ?? this.treeConfig.Transform;
      if (transform === false) return;
      const pField = this.treeConfig.parentField || this.treeConfig.ParentField || 'parentId';
      const key = Object.prototype.hasOwnProperty.call(rec, pField)
        ? pField
        : (Object.prototype.hasOwnProperty.call(rec, 'ParentId') ? 'ParentId'
          : (Object.prototype.hasOwnProperty.call(rec, 'parentId') ? 'parentId' : pField));
      if (rec[key] !== null && rec[key] !== undefined) return;
      const rootRaw = this.treeConfig.rootParentValue ?? this.treeConfig.RootParentValue ?? '0';
      // 与拖拽结算一致：根父值保持字符串，避免雪花/大整数被 Number 截断
      rec[key] = String(rootRaw);
    },
    isCommandDisabled(cmd) {
      if (this.isSaving || this.isLoading) return true;
      void this.commandsReady;
      void this.selectedRowId;
      void this.currentRow;
      void this.selectedRows;
      if (cmd.builtInAction === 'SaveData' && !this.hasPendingChanges()) return true;
      return isCommandDisabled(cmd, this.getCommandContext());
    },
    async executeCommand(cmd) {
      if (!this.uiConfig.commands?.some(item => item.code === cmd.code) || this.isCommandDisabled(cmd)) return;
      try {
        const exportMode = exportModeOf(cmd);
        if (exportMode) { await this.handleExport(exportMode); return; }
        if (cmd.builtInAction === 'AddRow') { await this.addNewRow(); return; }
        if (cmd.builtInAction === 'EditRow' || cmd.code === 'Edit' || cmd.code === 'EditRow' || (cmd.code && cmd.code.endsWith('_Edit'))) {
          await this.editSelectedRow();
          return;
        }
        if (cmd.builtInAction === 'OpenRecordView' || cmd.code === 'Detail' || (cmd.code && cmd.code.endsWith('_Detail'))) {
          await this.openRecordView();
          return;
        }
        if (cmd.builtInAction === 'SaveData') {
          await this.saveAllChanges();
          return;
        }
        if (cmd.builtInAction === 'DeleteRow' || cmd.code === 'Delete' || cmd.code === 'DeleteRow' || (cmd.code && cmd.code.endsWith('_Delete'))) {
          await this.deleteSelectedRows();
          return;
        }

        await this.executeAction(cmd, this.getCommandContext());
      } catch (err) {
        const message = err?.message || '命令执行失败';
        if (this.$toast?.error) this.$toast.error(message);
        else if (window.HostUI?.showError) window.HostUI.showError(message);
      }
    },
    shouldFetchData() {
      if (this.parentField) return isPresentId(this.parentId);
      return true;
    },
    /**
     * 用服务端返回的行换掉列表，未保存的新行留在末尾。
     * 翻页、排序、筛选、刷新都走这里，所以还没保存的行不会被静默冲掉。
     */
    setServerRows(rows) {
      this.tableData = [
        ...(rows || []).map(row => this.manuallyUpdatedRows.get(String(row.id ?? row.Id)) || row),
        ...this.stagedRows
      ];
    },
    /** 丢掉所有未保存的改动（换主记录、保存成功后调用）。 */
    async discardEdits() {
      const table = this.$refs.mainTable?.$refs?.vxeTableRef;
      await table?.clearEdit();
      await table?.revertData();
      this.discardPendingChanges();
    },
    discardPendingChanges() {
      if (this.stagedRows.length > 0) {
        this.tableData = this.tableData.filter(r => !(r && (r.isNew || r._isNew)));
      }
      this.removedRows = [];
      this.manuallyUpdatedRows.clear();
    },
    // Every operation replacing the master selection checks its child subtree first.
    async changeMaster(work) {
      if (!this.$refs.childPanel) { await work(); return true; }
      if (this.changingSelection) return false;
      this.changingSelection = true;
      try {
        if (!await confirmLeave(this.$refs.childPanel)) return false;
        await work();
        return true;
      } finally { this.changingSelection = false; }
    },
    setMasterSelection(row) {
      this.currentRow = row;
      this.selectedRowId = persistedRowId(row);
      this.$emit('row-selected', { id: this.selectedRowId, row });
    },
    fetchData(forceRefresh = false, query = {}) {
      return this.changeMaster(async () => {
        Object.assign(this, query);
        await this.loadData(forceRefresh);
      });
    },
    async loadData(forceRefresh = false) {
      const generation = ++this.loadGeneration;
      if (this.parentField && !isPresentId(this.parentId)) {
        // 没选主记录就没有可归属的父键，未保存的改动一并丢掉
        this.discardPendingChanges();
        this.tableData = [];
        this.total = 0;
        this.totalCapped = false;
        this.isLoading = false;
        return;
      }
      this.isLoading = true;
      this.loadError = '';
      try {
        const filterParts = [];
        const parentClause = entityIdEq(this.parentField, this.parentId);
        if (parentClause) filterParts.push(parentClause);
        if (this.rowFilter?.field) {
          const quotedRowVal = this.quoteFilterValue(this.rowFilter.value);
          if (quotedRowVal !== null) filterParts.push(`${this.rowFilter.field} eq ${quotedRowVal}`);
        }
        this.appendPageScopedFilters(filterParts);
        this.appendQueryPropertyFilters(filterParts);
        this.appendColumnFilters(filterParts);
        const result = await this.loadRows({ entity: this.dataEntityName, viewCode: this.effectiveViewCode,
          filter: filterParts.join(' and '), orderBy: this.buildOrderBy(),
          pageIndex: this.currentPage, pageSize: this.pageSize, columnFilters: this.columnFilters, context: this.context });
        if (generation !== this.loadGeneration) return;
        if (!result || !Array.isArray(result.items) || !Number.isFinite(result.total))
          throw new Error('loadRows 必须返回 { items: [], total: number }');
        const list = result.items;
        this.total = result.total;
        this.totalCapped = result.totalCapped === true;
        if (result.pageIndex) this.currentPage = result.pageIndex;
        if (result.pageSize) this.pageSize = result.pageSize;
        this.setServerRows(list.map(r => {
          const row = {
            ...r,
            id: r.id != null ? String(r.id) : (r.Id != null ? String(r.Id) : undefined),
            _checked: false
          };
          for (const k of Object.keys(r)) {
            const p = k.charAt(0).toUpperCase() + k.slice(1);
            const c = k.charAt(0).toLowerCase() + k.slice(1);
            if (!(p in row)) row[p] = r[k];
            if (!(c in row)) row[c] = r[k];
          }
          return row;
        }));
        this.applyTableComputedFields(this.tableData);
        this.selectedRows = [];
        this.setMasterSelection(null);
      } catch (err) {
        if (generation !== this.loadGeneration) return;
        this.loadError = err.message || '数据加载失败';
        this.$toast?.error(this.loadError);
      } finally {
        if (generation === this.loadGeneration) this.isLoading = false;
      }
    },
    async onPageChange({ currentPage, pageSize }) {
      if (this.currentPage === currentPage && this.pageSize === pageSize) return;
      if (this.total >= 0) {
        if (!await this.fetchData(true, { currentPage, pageSize })) await this.restoreQueryControls();
      } else {
        this.currentPage = currentPage;
        this.pageSize = pageSize;
      }
    },
    async restoreQueryControls() {
      const table = this.$refs.mainTable?.$refs?.vxeTableRef;
      if (!table) return;
      this.restoringQueryControls = true;
      try {
        for (const column of table.getColumns()) {
          if (!column.filters) continue;
          const vals = this.columnFilters[column.field] || [];
          await table.setFilter(column.field, [{ data: { vals, sVal: '' }, checked: vals.length > 0 }]);
        }
        if (this.sortField && this.sortOrder) await table.sort(this.sortField, this.sortOrder);
        else await table.clearSort();
      } finally { this.restoringQueryControls = false; }
    },
    selectedExportRows() {
      const checked = (this.selectedRows || []).filter(row => persistedRowId(row));
      if (checked.length) return checked;
      const current = this.currentRow || this.resolveCurrentRow();
      return persistedRowId(current) ? [current] : [];
    },
    async handleExport(mode) {
      const selected = mode === 'Selected' ? this.selectedExportRows() : [];
      if (mode === 'Selected' && selected.length === 0) {
        const message = this.showCheckboxColumn
          ? '请先勾选需要导出的数据记录'
          : '请先选择要导出的数据记录';
        this.$toast?.warning(this.t(message));
        return;
      }

      // 导出只换掉导出按钮。列表加载锁会把其它命令一起禁用，所以这里不碰 isLoading。
      // AbortController 不放进响应式数据：经 Proxy 调 abort() 会抛 Illegal invocation
      const abort = new AbortController();
      this.exportController = abort;
      this.exporting = true;
      try {
        const filterParts = [];
        const parentClause = entityIdEq(this.parentField, this.parentId);
        if (parentClause) filterParts.push(parentClause);
        this.appendPageScopedFilters(filterParts);
        this.appendQueryPropertyFilters(filterParts);
        this.appendColumnFilters(filterParts);

        const payload = {
          exportMode: mode,
          mode: mode,
          entityName: this.entityName,
          selectedIds: mode === 'Selected' ? selected.map(row => persistedRowId(row)) : [],
          filter: filterParts.join(' and '),
          orderBy: this.buildOrderBy(),
          pageIndex: this.currentPage,
          pageSize: this.pageSize
        };

        if (!this.exportRows) throw new Error(this.t('此列表未提供导出方法'));
        const { blob, fileName } = await this.exportRows({ ...payload, viewCode: this.effectiveViewCode, signal: abort.signal });
        const downloadUrl = window.URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = downloadUrl;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);
        window.URL.revokeObjectURL(downloadUrl);
        this.$toast?.success(this.t('导出成功'));
      } catch (err) {
        if (abort.signal.aborted) {
          if (!this.isUnmounted) this.$toast?.info(this.t('已取消导出'));
          return;
        }
        console.error('Export failed:', err);
        this.$toast?.error(err.message || this.t('导出失败'));
      } finally {
        if (this.exportController === abort) {
          this.exportController = null;
          this.exporting = false;
        }
      }
    },
    cancelExport() { this.exportController?.abort(); },
    onCellClick(params) { return this.onRowSelected(params); },
    async onRowSelected({ row, column } = {}) {
      if (!row || column?.type === 'checkbox' || column?.className?.includes('col--checkbox')) return;
      // 未保存的行没有主键。不能把「两边都是 null」当成同一行，否则点不中、配置授权打不开。
      const nextId = persistedRowId(row);
      const sameRow = this.currentRow === row || (nextId != null && nextId === this.selectedRowId);
      if (sameRow || this.changingSelection) return;
      const table = this.$refs.mainTable?.$refs?.vxeTableRef;
      const changed = await this.changeMaster(async () => {
        this.setMasterSelection(row);
        await table?.setCurrentRow(row);
      });
      if (changed) await this.ensureCurrentRowVisible(row);
      if (!changed) {
        // Ignore the current-change emitted when restoring the old highlight.
        this.changingSelection = true;
        try {
          if (this.currentRow) await table?.setCurrentRow(this.currentRow);
          else await table?.clearCurrentRow();
        } finally { this.changingSelection = false; }
      }
    },
    async ensureCurrentRowVisible(row) {
      const table = this.$refs.mainTable?.$refs?.vxeTableRef;
      if (!table || !row || typeof table.scrollToRow !== 'function') return;
      await this.$nextTick();
      await new Promise(resolve => {
        if (typeof requestAnimationFrame === 'function') requestAnimationFrame(() => requestAnimationFrame(resolve));
        else setTimeout(resolve, 0);
      });
      await table.scrollToRow(row);
    },
    isRowEditable(row) { return !this.isSaving && this.canEditRow(row); },
    activeCellMethod({ row, column }) {
      if (!this.isRowEditable(row)) return false;
      const propName = column?.field;
      if (!propName) return true;

      const props = (this.uiConfig.listProperties && this.uiConfig.listProperties.length > 0)
        ? this.uiConfig.listProperties
        : (this.uiConfig.properties || []);
      const colMeta = props.find(p => p.propertyName && p.propertyName.toLowerCase() === propName.toLowerCase());
      if (!colMeta) return true;

      const ctx = { isNew: !!(row?.isNew || (!row?.id && !row?.Id)) };
      const data = { ...row, isNew: ctx.isNew };
      if (window.AclUiRules) {
        if (!window.AclUiRules.isVisible(colMeta, data, ctx)) return false;
        if (window.AclUiRules.isReadonly(colMeta, data, ctx)) return false;
        if (window.AclUiRules.isDisabled(colMeta, data, ctx)) return false;
        return true;
      }

      if (colMeta.isReadonly) return false;
      if (ctx.isNew) {
        if (colMeta.isReadonlyOnInsert) return false;
      } else {
        if (colMeta.isReadonlyOnUpdate) return false;
      }
      return true;
    },
    handleEditActived({ row, column }) {
      if (!this.activeCellMethod({ row, column })) {
        const $table = this.$refs.mainTable?.$refs?.vxeTableRef;
        if ($table && $table.clearEdit) {
          $table.clearEdit();
        }
      }
    },
    async addNewRow() {
      if (this.resolvedEditMode === EditMode.Tab) {
        await this.requestRecord(null, true, false);
        return;
      }

      const newRecord = { ...this.buildStagedRow(), ...this.createRow() };

      if (this.prepareNewRow) await this.prepareNewRow(newRecord);

      if (this.resolvedEditMode === EditMode.Dialog) {
        await this.requestRecord(newRecord, true, false);
      } else {
        // 未声明时插在第一行。声明 Last 时追加到当前列表末尾，并在已加载全部行时写下 SortOrder，保存后仍排在最后。
        const atEnd = newRowPositionOf(this.uiConfig) === 'last';
        if (atEnd) {
          const loadedAll = !(this.total >= 0) || this.total <= this.tableData.length;
          if (loadedAll) {
            const order = sortOrderForInsertedRow(this.tableData, 'last');
            newRecord.sortOrder = order;
            newRecord.SortOrder = order;
          }
          this.tableData.push(newRecord);
        } else {
          this.tableData.unshift(newRecord);
        }
        await this.$nextTick();
        await this.$refs.mainTable?.beginEditRow(newRecord);
        await this.ensureCurrentRowVisible(newRecord);
      }
    },
    async editSelectedRow() {
      let target = (this.selectedRows && this.selectedRows.length > 0)
        ? this.selectedRows[0]
        : this.currentRow || this.resolveCurrentRow();
      if (!target) {
        this.$toast?.warning('请先选择要修改的行');
        return;
      }

      if (this.resolvedEditMode !== EditMode.Inline) {
        await this.requestRecord(target, false, false);
        return;
      }
      await this.$refs.mainTable?.beginEditRow(target);
    },
    missingRequiredLabels(row) {
      const props = this.uiConfig?.listProperties || this.uiConfig?.properties || [];
      const missing = [];
      for (const prop of props) {
        if (!prop.isRequired) continue;
        const key = prop.propertyName;
        const value = this.getRowValue(row, key);
        if (value == null || (typeof value === 'string' && value.trim() === '')) {
          missing.push(prop.label || key);
        }
      }
      return missing;
    },
    async requestRecord(row, isNew, isView) {
      if (!this.openRecord) throw new Error('此列表未提供详情编辑方法');
      await this.openRecord({ row, isNew, isView, mode: this.resolvedEditMode,
        viewCode: this.effectiveViewCode, config: this.formUiConfig });
    },
    async openRecordView() {
      const row = this.selectedRows?.[0] || this.currentRow || this.resolveCurrentRow();
      if (!row) { this.$toast?.warning('请先选择要查看详情的行'); return; }
      await this.requestRecord(row, false, true);
    },
    async onCellDblclick({ row }) {
      if (this.resolvedEditMode !== EditMode.Inline) {
        await this.onRowSelected({ row });
        if (this.changingSelection) return;
        const id = persistedRowId(row);
        const opened = (id != null && this.selectedRowId === id) || (id == null && this.currentRow === row);
        if (!opened) return;
        try { await this.requestRecord(row, false, false); }
        catch (error) { this.$toast?.error(error.message || '打开详情失败'); }
      }
    },
    async deleteSelectedRows() {
      let targets = (this.selectedRows && this.selectedRows.length > 0)
        ? [...this.selectedRows]
        : [];
      if (targets.length === 0) {
        const current = this.currentRow || this.resolveCurrentRow();
        if (current) targets = [current];
      }

      if (targets.length === 0) {
        this.$toast?.warning(this.t('请先选择要删除的行'));
        return;
      }

      const count = targets.length;
      const msg = count === 1 ? this.t('确定要删除当前选中的记录吗？') : this.t('确定要删除选中的 {0} 条记录吗？', count);
      const confirmed = await window.HostUI.confirmAsync(this.t('删除确认'), msg);
      if (!confirmed) return;

      const addedRemoved = [];
      await this.changeMaster(async () => {
        // 未保存的新行直接从 tableData 拿掉；已有行先记下来藏起来：
        // 有工具栏「保存」按钮时由用户点保存统一提交；无「保存」按钮（弹窗模式页）时立刻走同一保存管道落库。
        for (const row of targets) {
          if (!row) continue;
          if (row.isNew || row._isNew) {
            const idx = this.tableData.indexOf(row);
            if (idx >= 0) this.tableData.splice(idx, 1);
            this.manuallyUpdatedRows.delete(String(row.id ?? row.Id));
            continue;
          }
          const id = row.id ?? row.Id;
          if (id == null || this.removedIds.has(String(id))) continue;
          this.removedRows.push(row);
          addedRemoved.push(row);
          this.manuallyUpdatedRows.delete(String(row.id ?? row.Id));
        }
        this.selectedRows = [];
        this.isAllChecked = false;
        this.setMasterSelection(null);
      });

      if (addedRemoved.length > 0 && !this.hasSaveCommand()) {
        const committed = await this.saveAllChanges();
        if (!committed) {
          const rollbackIds = new Set(addedRemoved.map(r => String(r.id ?? r.Id)));
          this.removedRows = this.removedRows.filter(r => !rollbackIds.has(String(r.id ?? r.Id)));
        }
      }
    },
    hasSaveCommand() {
      const cmds = this.uiConfig?.commands || [];
      return cmds.some(c => c && c.builtInAction === 'SaveData');
    },
    normalizeRecordPayload(record) {
      const rec = { ...(record || {}) };
      delete rec._checked;
      delete rec._isNew;
      Object.keys(rec).forEach(key => {
        if (rec[key] === '') rec[key] = null;
      });
      return rec;
    },
    /** 列表列都能改时，才把 vxe 的行差异当成未保存。只读树（角色权限）加载时会改父级字段，不能因此拦住换行。 */
    listHasEditableColumn() {
      const cols = this.uiConfig?.listProperties || [];
      if (!cols.length) return true;
      return cols.some(col => col && col.isReadonly !== true);
    },
    getPendingChangeCount() {
      const insertCount = this.stagedRows.length;
      const removeCount = this.removedRows.length;
      const removedSet = new Set(this.removedRows.map(row => persistedRowId(row)).filter(Boolean));
      const vxeUpdates = this.listHasEditableColumn()
        ? (this.$refs.mainTable?.$refs?.vxeTableRef?.getUpdateRecords() || [])
        : [];
      const updateIds = new Set(
        [...vxeUpdates, ...this.manuallyUpdatedRows.values()]
          .filter(row => !isUnsavedRow(row))
          .map(row => persistedRowId(row))
          .filter(id => id && !removedSet.has(id))
      );
      return insertCount + updateIds.size + removeCount;
    },
    hasPendingChanges() {
      return this.getPendingChangeCount() > 0;
    },
    isSavePending() {
      // 写入成功后的列表刷新不再是“保存中”：刷新若遇到会话失效并跳转登录，
      // beforeunload 不应把已提交的数据误报成未保存。isSaving 仍用于锁住表格直到刷新结束。
      return this.isSaving && !this.saveCommitted;
    },
    async saveAllChanges() {
      if (this.isSaving) return false;
      this.isSaving = true;
      this.saveCommitted = false;
      try {
        await this.submitChanges();
        return this.saveCommitted;
      } finally {
        this.isSaving = false;
        this.saveCommitted = false;
      }
    },
    async submitChanges() {
      const $table = this.$refs.mainTable?.$refs?.vxeTableRef;
      if (!$table) return;

      if ($table.clearEdit) {
        await $table.clearEdit();
      }

      // 新增与删除由本组件记账（stagedRows / removedRows），不问 vxe 的内部暂存，
      // 这样列重建、翻页都不会把它们弄丢；改动行仍取 vxe 的差异并并上手工记录的那批。
      const insertRecords = this.stagedRows;
      const vxeUpdates = $table.getUpdateRecords() || [];
      const allUpdates = new Map([...vxeUpdates, ...this.manuallyUpdatedRows.values()]
        .filter(row => persistedRowId(row))
        .map(row => [persistedRowId(row), row]));
      const removeRecords = this.removedRows;
      const removedSet = new Set(removeRecords.map(row => persistedRowId(row)).filter(Boolean));
      const updateRecords = [...allUpdates.values()].filter(r =>
        !isUnsavedRow(r) && !removedSet.has(persistedRowId(r)));

      if (insertRecords.length === 0 && updateRecords.length === 0 && removeRecords.length === 0) {
        this.$toast?.info(this.t('暂无修改需要保存'));
        return;
      }

      const normalizeRecords = (records) => {
        return records.map(record => {
          const rec = { ...record };
          // Sealed list navigations are not edit instructions. Submit only explicitly edited children.
          const stagedChildren = new Set((record._editedChildProperties || []).map(name => name.toLowerCase()));
          for (const child of [...(this.formUiConfig?.children || this.uiConfig.children || []),
            ...(this.formUiConfig?.detailProperties || []), ...(this.uiConfig.listProperties || [])]
              .filter(prop => prop.childEntityName || prop.selection?.storage === 'collection')) {
            const prop = child.propertyName;
            if (!prop || stagedChildren.has(prop.toLowerCase())) continue;
            delete rec[prop];
            delete rec[prop.charAt(0).toLowerCase() + prop.slice(1)];
          }
          delete rec.__editedChildren;
          rec.__editedChildren = [...stagedChildren];
          delete rec._editedChildProperties;
          delete rec._isDirty;
          delete rec.isNew;
          Object.keys(rec).forEach(key => {
            if (rec[key] === '') {
              rec[key] = null;
            }
          });
          // transform 树入表前把 RootParentValue 归一成了 null；写回库前还原，避免根节点 parentId 丢成 null
          this.restoreTreeRootParentForSave(rec);
          return prepareEntityPayload(JSON.parse(JSON.stringify(rec)));
        });
      };

      const listProps = this.uiConfig.listProperties || this.uiConfig.properties || [];
      const requiredProps = listProps.filter(p => p.isRequired);
      if (requiredProps.length > 0) {
        const checkRequired = (record, idx, template) => {
          for (const prop of requiredProps) {
            const k = prop.propertyName;
            const label = prop.label || k;
            const v = this.getRowValue(record, k);
            if (v === null || v === undefined || (typeof v === 'string' && v.trim() === '')) {
              return this.t(template, idx + 1, label);
            }
          }
          return null;
        };

        for (let i = 0; i < insertRecords.length; i++) {
          const errMsg = checkRequired(insertRecords[i], i, '新增第 {0} 行【{1}】不能为空，请输入必填内容！');
          if (errMsg) {
            this.$toast?.warning(errMsg);
            return;
          }
        }

        for (let i = 0; i < updateRecords.length; i++) {
          const errMsg = checkRequired(updateRecords[i], i, '修改第 {0} 行【{1}】不能为空，请输入必填内容！');
          if (errMsg) {
            this.$toast?.warning(errMsg);
            return;
          }
        }
      }

      const payload = {
        entity: this.dataEntityName,
        viewCode: this.effectiveViewCode || undefined,
        inserts: normalizeRecords(insertRecords),
        updates: normalizeRecords(updateRecords),
        deletes: removeRecords
      };

      try {
        await this.saveChanges(payload);
        this.$toast?.success(this.t('所有修改已保存'));
        if (this.parentField && this.parentId) {
          delete this.childCacheMap[this.parentId];
        }
        // keep-source 仍保留着提交前的行快照；提交成功后先确认这些差异，
        // 否则 beforeunload 会把已保存的行继续当成未保存修改。
        if ($table.revertData) await $table.revertData();
        this.discardPendingChanges();
        this.saveCommitted = true;
        await this.fetchData(true);
        this.$emit('saved');
      } catch (e) {
        this.$toast?.error(this.t('保存失败: {0}', e.message || e));
      }
    }
  }
};
</script>

<style scoped>
.acl-list-view {
  width: 100%;
  flex: 1;
  box-sizing: border-box;
  background-color: var(--acl-color-bg-page, #f5f7fa);
}

.acl-list-shell {
  display: flex;
  flex: 1;
  min-height: 0;
  gap: var(--acl-space-sm, 8px);
}

.acl-list-shell.has-filter-tree .acl-list-main {
  min-width: 0;
  flex: 1;
  display: flex;
  flex-direction: column;
  min-height: 0;
}

.acl-list-main {
  flex: 1;
  min-width: 0;
  min-height: 0;
  display: flex;
  flex-direction: column;
}

.acl-filter-tree {
  width: 220px;
  flex: 0 0 220px;
  display: flex;
  flex-direction: column;
  min-height: 0;
  background: var(--acl-color-bg-card, #ffffff);
  border: 1px solid var(--acl-color-border);
  border-radius: var(--acl-btn-border-radius, 4px);
}

.acl-filter-tree-title {
  padding: 8px 10px 4px;
  font-size: var(--acl-font-size-base, 12px);
  font-weight: 600;
  color: var(--acl-color-text-primary);
}

.acl-filter-tree-search {
  margin: 0 8px 6px;
  height: 28px;
  border: 1px solid var(--acl-color-border);
  border-radius: var(--acl-btn-border-radius, 4px);
  padding: 0 8px;
  font-size: var(--acl-font-size-base, 12px);
  background: var(--acl-color-bg-card);
  color: var(--acl-color-text-primary);
}

.acl-filter-tree-scroll {
  flex: 1;
  overflow: auto;
  padding-bottom: 8px;
}

.acl-filter-tree-node {
  display: block;
  width: 100%;
  text-align: left;
  border: none;
  background: transparent;
  color: var(--acl-color-text-primary);
  font-size: var(--acl-font-size-base, 12px);
  line-height: 28px;
  cursor: pointer;
  padding-right: 8px;
}

.acl-filter-tree-node:hover {
  background: var(--acl-color-bg-hover);
}

.acl-filter-tree-node.is-active {
  background: var(--acl-color-primary-bg, var(--acl-color-bg-selected));
  color: var(--acl-color-primary);
}

.acl-filter-tree-node.is-disabled {
  opacity: 0.5;
  cursor: not-allowed;
}

.acl-card {
  background-color: var(--acl-color-bg-card, #ffffff);
  box-shadow: none;
}

.acl-grid-thumb {
  max-width: var(--acl-list-row-height, var(--acl-table-row-height, 24px));
  max-height: calc(var(--acl-list-row-height, var(--acl-table-row-height, 24px)) - 4px);
  object-fit: contain;
  vertical-align: middle;
  border-radius: 2px;
}

.acl-memo-preview {
  display: inline-block;
  max-width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.acl-editor-overlay {
  width: 100%;
  height: 100%;
  display: flex;
  align-items: center;
  box-sizing: border-box;
  overflow: hidden;
}

.acl-editor-overlay > * {
  min-width: 0 !important;
  max-width: 100% !important;
}

.acl-cell-editor {
  width: 100% !important;
  height: 100% !important;
  min-width: 0 !important;
  max-width: 100% !important;
  box-sizing: border-box !important;
  margin: 0 !important;
}

.acl-editor-overlay .vxe-default-select {
  width: 100%;
  height: 100%;
  min-width: 0;
  max-width: 100%;
  box-sizing: border-box;
  font-size: 12px;
  background-color: var(--acl-color-bg-card, #ffffff);
  color: var(--acl-color-text-primary, #303133);
  border: 1px solid var(--acl-color-primary, #0078d4);
  border-radius: 2px;
  padding: 0 4px;
  outline: none;
}

</style>
