<template>
  <Teleport to="body">
    <div
      v-if="visible"
      class="acl-lookup-modal-backdrop"
      @mousedown.stop
      @click.stop
      @keydown.esc="close">

      <div
        class="acl-lookup-modal-dialog"
        ref="dialog"
        role="dialog"
        aria-modal="true"
        :aria-label="modalTitle"
        @keydown.tab="trapFocus"
        @mousedown.stop
        @click.stop>

        <!-- Header -->
        <div class="acl-modal-header">
          <h3 class="acl-modal-title">
            {{ modalTitle }}
          </h3>
          <fluent-button appearance="subtle" class="acl-modal-close-btn" @click="close" :aria-label="t('关闭')">
            <iconify-icon icon="fluent:dismiss-24-regular" class="acl-modal-close-icon"></iconify-icon>
          </fluent-button>
        </div>

        <PageQueryBar :query-properties="queryProperties" :query-params="queryParams" @search="applyQuery" @reset="resetSearch" />

        <!-- 错误提示 -->
        <div v-if="error" class="acl-alert-danger" role="alert" style="margin-bottom: 8px; padding: 6px 10px; font-size: 12px; display: flex; align-items: center; justify-content: space-between;">
          <span>{{ error }}</span>
          <fluent-button appearance="subtle" style="height: 20px;" @click="initialize">{{ t('重试') }}</fluent-button>
        </div>

        <!-- Selection Table -->
        <div class="acl-modal-table-container">
          <AclTable ref="lookupTableRef" :data="tableRows" :columns="tableColumns" key-field="__selectionKey"
            :show-checkbox="true" :selection-mode="multiple ? 'multiple' : 'single'" :can-select-row="canSelectTableRow"
            :selected-id="multiple ? null : selectedKeys[0]" :loading="loading" :tree-config="treeConfig"
            :server-total="coversAll ? -1 : total" :page-index="page" :page-size="pageSize" :page-sizes="[10,20,50,100,200]" :show-pager="!definition?.tree"
            :sort-config="{remote: true}" :filter-config="{remote: true}"
            @page-change="handlePageChange" @sort-change="handleSortChange" @filter-change="handleFilterChange"
            @selection-change="handleSelectionChange" @cell-dblclick="handleCellDblclick" />
        </div>

    <AclSelectionUnavailable :keys="unavailableKeys" :locked-keys="lockedKeys" :disabled="!ready || loading || !!error" @remove="removeUnavailable" />
        <!-- Footer -->
        <div class="acl-modal-footer">
          <div class="acl-modal-selected-summary">
            {{ t('已选 {0} 项', selectedKeys.length) }}
          </div>
          <div style="display: flex; gap: 8px;">
            <fluent-button appearance="secondary" @click="close">{{ t('取消') }}</fluent-button>
            <fluent-button appearance="primary" :disabled="!ready || loading || !!error" @click="confirm">{{ t('确定') }}</fluent-button>
          </div>
        </div>

      </div>
    </div>
  </Teleport>
</template>

<script>
import AclSelectionUnavailable from './AclSelectionUnavailable.vue';
import selectionPickerSession from './helpers/selectionPickerSession.js';
import AclTable from './AclTable.vue';
import PageQueryBar from './views/components/PageQueryBar.vue';
import { readColumnFilters } from './views/helpers/columnSchema.js';
export default {
  name:'AclModalPicker',mixins:[selectionPickerSession],components:{AclSelectionUnavailable,AclTable,PageQueryBar},
  computed: {
    queryProperties() {
      const fields=this.definition?.queryProperties || [];
      return fields.length?fields:[{propertyName:'keyword',label:this.t('关键词'),editorType:'Text',searchOnEnter:true}];
    },
    tableRows() { return this.items.map(item => ({...item.data, __selectionKey:item.key, __selectionItem:item,
      nodeKey:item.nodeKey,parentNodeKey:item.parentNodeKey,_checked:this.selectedKeys.includes(item.key)})); },
    tableColumns() { return (this.definition?.columns || []).map((column,index) => ({propertyName:column.field,label:column.title,width:column.width,
      treeNode:!!this.definition?.tree && index===0,
      sortable:!!this.definition?.supportsColumnQuery,filterable:!!this.definition?.supportsColumnQuery})); },
    modalTitle() {
      return this.definition?.title || this.t('数据选择');
    },
    treeConfig() {
      return this.definition?.tree
        ? { transform: true, rowField: 'nodeKey', parentField: 'parentNodeKey', childrenField: 'children', expandAll: true }
        : null;
    },

  },
  methods: {
    applyQuery() {
      this.appliedQuery=Object.fromEntries(Object.entries(this.queryParams).filter(([key,value])=>key!=='keyword' && value!=null && String(value).trim()!=='').map(([key,value])=>[key,String(value).trim()]));
      this.keyword=String(this.queryParams.keyword || '');
      this.search();
    },
    async resetSearch() {
      this.queryParams={};this.appliedQuery={};this.keyword='';this.sortField=null;this.sortOrder=null;this.columnFilters={};this.page=1;
      this._restoringQuery=true;
      try {const table=this.$refs.lookupTableRef?.$refs?.vxeTableRef;await table?.clearSort();await table?.clearFilter();}
      finally {this._restoringQuery=false;}
      await this.loadPage();
    },
    canSelectTableRow(row) { const item=row.__selectionItem;return this.ready && !this.loading && !this.error && item.selectable !== false && (!this.mustBeLeaf || item.isLeaf === true); },
    handleSelectionChange({rows}) {
      if(!this.ready || this.loading || this.error)return;
      const selected=rows.map(row=>row.__selectionItem);
      if(!this.multiple){const row=selected.find(item=>!this.selectedKeys.includes(item.key)) || selected[0];if(row)this.toggle(row,true);return;}
      this._state.setPageSelection(this.items,selected.map(item=>item.key));this.sync();
    },
    handleSortChange({field,order}) { if(this._restoringQuery)return;this.sortField=order?field:null;this.sortOrder=order||null;this.page=1;this.loadPage(); },
    handleFilterChange(params) {
      if(this._restoringQuery)return;
      const table=this.$refs.lookupTableRef?.$refs?.vxeTableRef;
      this.columnFilters=readColumnFilters(table,params);this.page=1;this.loadPage();
    },
    handleCellDblclick({ row }) {
      row=row?.__selectionItem || row;
      if (!this.multiple && row && row.selectable !== false && (!this.mustBeLeaf || row.isLeaf === true)) {
        this.toggle(row, true);
        this.confirm();
      }
    },
    trapFocus(event) {
      const controls = [...this.$refs.dialog.querySelectorAll('input:not([disabled]),button:not([disabled]),[tabindex="0"]')].filter(element => element.offsetParent !== null);
      if (!controls.length) return;
      const first = controls[0], last = controls[controls.length - 1];
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    },
    onPickerOpening() { this._returnFocus ??= document.activeElement; },
    onPickerReady() { this.$refs.dialog?.querySelector('fluent-text-input')?.focus(); },
    onPickerClosed() { const previous=this._returnFocus;this._returnFocus=null;this.$nextTick(()=>previous?.isConnected && previous.focus()); }
  }
};
</script>

<style scoped>
.acl-lookup-modal-backdrop {
  position: fixed;
  inset: 0;
  background: var(--acl-dialog-overlay-bg, rgba(0, 0, 0, 0.45));
  backdrop-filter: blur(2px);
  z-index: 1000000;
  display: flex;
  align-items: center;
  justify-content: center;
}

.acl-lookup-modal-dialog {
  width: var(--acl-dialog-width, 780px);
  height: var(--acl-dialog-height, 520px);
  max-width: 95vw;
  max-height: 85vh;
  background: var(--acl-color-bg-card, #ffffff);
  border-radius: var(--acl-radius-lg, 8px);
  box-shadow: 0 16px 48px rgba(0, 0, 0, 0.25);
  border: 1px solid var(--acl-color-border-light, #e2e8f0);
  display: flex;
  flex-direction: column;
  padding: 16px 20px;
  box-sizing: border-box;
}

.acl-modal-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  border-bottom: 1px solid var(--acl-color-border-light, #e2e8f0);
  padding-bottom: 10px;
  margin-bottom: 12px;
}

.acl-modal-title {
  margin: 0;
  font-size: var(--acl-font-size-h1, 15px);
  font-weight: 600;
  color: var(--acl-color-text-primary, #333333);
}

.acl-modal-close-btn {
  height: 24px !important;
  min-width: 24px !important;
  padding: 0 !important;
}

.acl-modal-close-icon {
  font-size: 16px;
  color: var(--acl-color-text-muted, #999999);
}

.acl-modal-table-container {
  flex: 1;
  min-height: 220px;
  position: relative;
  overflow: hidden;
}

.acl-modal-footer {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-top: 12px;
  border-top: 1px solid var(--acl-color-border-light, #e2e8f0);
  padding-top: 12px;
}

.acl-modal-selected-summary {
  font-size: var(--acl-font-size-base, 12px);
  color: var(--acl-color-text-secondary, #555555);
}

</style>
