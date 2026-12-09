<template>
  <div class="acl-content-items">
    <div v-if="!embedded" class="acl-content-items__header">
      <div>
        <span class="acl-content-items__title">{{ domainName || '模型数据' }}</span>
        <span v-if="contentType" class="acl-content-items__subtitle">{{ contentType }}</span>
      </div>
    </div>

    <div v-if="can('View') && !contentType" class="acl-content-items__types">
      <p v-if="types.length === 0" class="acl-content-items__empty">还没有可列表的模型。先在「模型定义」里建一个，并勾上「出现在模型数据」。</p>
      <button v-for="type in types" :key="type.name" type="button" class="acl-content-items__type" @click="openType(type.name)">
        <span class="acl-content-items__type-name">{{ type.displayName || type.name }}</span>
        <span class="acl-content-items__type-code">{{ type.name }}</span>
        <span v-if="type.description" class="acl-content-items__type-desc">{{ type.description }}</span>
      </button>
    </div>

    <div v-else-if="can('View')" class="acl-content-items__table">
      <p v-if="error" class="acl-content-items__error">{{ error }}</p>
      <PageListView v-if="metaType === contentType" ref="list" :key="contentType"
        :entity-name="'Content.' + contentType" :view-code="'ContentItems.' + contentType"
        :custom-table-id="'contentitems_' + contentType" :ui-config="listConfig"
        :context="{ contentType, columns, filterCodeByField }"
        :load-rows="loadRows" :save-changes="saveChanges" :execute-action="executeAction"
        :open-record="openRecord" />
    </div>
    <p v-if="!can('View') && error" class="acl-content-items__error">{{ error }}</p>
    <ContentItemEditor v-if="editor.open" :content-type="contentType" :domain-name="domainName"
      :ui-config="uiConfig" :item="editor.item" :can-save="editor.item ? can('Save') : can('Add')"
      @close="editor.open = false" @saved="$refs.list.onListSaved()" />
  </div>
</template>

<script>
import PageListView from '/_content/ACLPlugins.Core/vue-components/views/components/PageListView.vue';
import ContentItemEditor from './ContentItemEditor.vue';
import { contentGet, contentSend } from './contentApi.js';
import { isBuiltinColumn } from './contentFields.js';
import { confirmLeave } from '/_content/ACLPlugins.Core/vue-components/helpers/pendingChanges.js';

function flatKey(name) { return String(name || '').replaceAll('.', '__'); }
function show(value) {
  if (value == null) return '';
  if (typeof value === 'boolean') return value ? '是' : '否';
  return Array.isArray(value) ? value.join(', ') : value;
}

export default {
  name: 'ContentItems',
  components: { PageListView, ContentItemEditor },
  props: {
    contentType: { type: String, default: '' },
    embedded: { type: Boolean, default: false },
    grantedActions: { type: Array, default: null }
  },
  data() {
    return { loadedActions: [], actionsLoaded: false, error: '', domainName: '', creatable: false,
      uiConfig: {}, columns: [], actions: [], types: [], filterCodeByField: {}, metaType: '',
      metadataGeneration: 0, editor: { open: false, item: null } };
  },
  computed: {
    tableColumns() {
      const columns = this.columns.map(col => ({ propertyName: col.field, label: col.title,
        minWidth: 120, isReadonly: true, filterable: col.filterable }));
      const prefix = [];
      if (!this.columns.some(c => isBuiltinColumn(this.contentType, c.field, 'code')))
        prefix.push({ propertyName: 'code', label: '编码', width: 160, isReadonly: true, filterable: true });
      if (!this.columns.some(c => isBuiltinColumn(this.contentType, c.field, 'name')))
        prefix.push({ propertyName: 'name', label: '名称', width: 180, isReadonly: true, filterable: true });
      return [...prefix, ...columns];
    },
    listConfig() {
      const builtIns = { Add: 'AddRow', Save: 'EditRow', Delete: 'DeleteRow' };
      const commands = this.actions.filter(action => builtIns[action.key] && this.can(action.key)
        && (action.key !== 'Add' || this.creatable)).map(action => ({
          code: action.key, label: action.label, icon: action.icon, builtInAction: builtIns[action.key] }));
      // 新增和修改在表单里当场保存。这个保存只提交列表暂存的删除，按钮名与其他列表一致。
      if (this.can('Delete')) commands.push({ code: 'SaveData', label: this.t('保存'), builtInAction: 'SaveData' });
      commands.push({ code: 'Refresh', label: this.t('刷新'), icon: 'fluent:arrow-sync-16-regular' });
      return { entityName: 'Content.' + this.contentType, domainName: this.domainName, editMode: 1,
        isServerPaging: true, isServerSort: true, listProperties: this.tableColumns, commands };
    }
  },
  watch: { contentType: { immediate: true, handler() { this.reload(); } } },
  beforeUnmount() { this.metadataGeneration++; },
  methods: {
    can(key) { return (this.grantedActions ?? this.loadedActions).includes(key); },
    openType(name) {
      const path = '/ext/ACLPlugins.Core.Foundation/content/ContentTypes'
        + '?type=' + encodeURIComponent(name) + '&tab=data';
      this.$host.navigateTo(path);
    },
    async reload() {
      const generation = ++this.metadataGeneration;
      const type = this.contentType;
      this.error = '';
      this.metaType = '';
      this.editor.open = false;
      try {
        if (this.grantedActions === null && !this.actionsLoaded) {
          const actions = await contentGet('/api/content/actions');
          if (generation !== this.metadataGeneration) return;
          this.loadedActions = actions;
          this.actionsLoaded = true;
        }
        if (!this.can('View')) return;
        if (!type) {
          const types = await contentGet('/api/content/types');
          if (generation === this.metadataGeneration) this.types = types;
          return;
        }
        const meta = await contentGet('/api/content/ui?contentType=' + encodeURIComponent(type));
        if (generation !== this.metadataGeneration) return;
        this.domainName = meta.displayName;
        this.creatable = meta.creatable;
        this.uiConfig = meta.uiConfig;
        this.actions = meta.actions;
        const codes = {};
        this.columns = meta.listColumns.map(col => {
          const field = flatKey(col.propertyName);
          const code = col.valuePath.length >= 2 ? col.valuePath[1] : col.propertyName.split('.').pop();
          codes[field] = code;
          return { field, title: col.label, filterable: col.filterable };
        });
        this.filterCodeByField = codes;
        this.metaType = type;
      } catch (error) {
        if (generation === this.metadataGeneration) this.error = error.message;
      }
    },
    async loadRows({ pageIndex, pageSize, columnFilters, orderBy, context }) {
      if (!this.can('View')) throw new Error('无权限');
      const { contentType, columns, filterCodeByField } = context;
      const params = new URLSearchParams({ contentType, skip: String((pageIndex - 1) * pageSize), take: String(pageSize) });
      const filters = Object.entries(columnFilters || {}).map(([field, values]) => ({
        field: field === 'code' || field === 'name' ? field : filterCodeByField[field], values
      }));
      if (filters.length) params.set('filters', JSON.stringify(filters));
      if (orderBy) {
        const [field, direction] = orderBy.split(' ');
        params.set('sort', field === 'code' || field === 'name' ? field : filterCodeByField[field]);
        params.set('desc', String(direction === 'desc'));
      }
      const payload = await contentGet('/api/content/items?' + params);
      return { total: payload.total, totalCapped: payload.totalCapped === true, items: payload.items.map(item => {
        const row = { ...item, id: [item.code, item.orgId, item.enterpriseId].join('\u001f'), form: item.form || {} };
        Object.entries(row.form).forEach(([key, value]) => { row[flatKey(key)] = show(value); });
        for (const col of columns) {
          for (const key of ['code', 'name']) {
            if (isBuiltinColumn(contentType, col.field, key) && (row[col.field] == null || row[col.field] === ''))
              row[col.field] = item[key];
          }
        }
        return row;
      }) };
    },
    async saveChanges({ inserts, updates, deletes }) {
      if (!this.can('Delete')) throw new Error('无权限');
      if (inserts.length || updates.length) throw new Error('模型数据通过表单保存');
      await contentSend('/api/content/items/delete-batch?contentType=' + encodeURIComponent(this.contentType),
        'POST', { keys: deletes.map(row => row.code) });
    },
    async openRecord({ row, isNew }) {
      if (!this.can('View') || !this.can(isNew ? 'Add' : 'Save') || (isNew && !this.creatable)) throw new Error('无权限');
      if (!await confirmLeave(this.$el)) return;
      this.editor = { open: true, item: isNew ? null : row };
    },
    async executeAction(command) {
      if (command.code !== 'Refresh') throw new Error('未知的模型数据动作');
      if (await confirmLeave(this.$el)) await this.$refs.list.fetchData(true);
    }
  }
};
</script>
<style>
.acl-content-items {
  height: 100%;
  display: flex;
  flex-direction: column;
  gap: 8px;
  min-height: 0;
  color: var(--acl-color-text-primary);
  font-family: var(--acl-font-family);
  font-size: var(--acl-font-size-base, 12px);
}
.acl-content-items__header { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
.acl-content-items__title { font-size: 14px; font-weight: 600; }
.acl-content-items__subtitle { margin-left: 8px; color: var(--acl-color-text-muted); }
.acl-content-items__actions { display: flex; gap: 8px; }
.acl-content-items__table { flex: 1; min-height: 0; display: flex; flex-direction: column; }
.acl-content-items__types { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 10px; }
.acl-content-items__type {
  text-align: left;
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 12px;
  background: var(--acl-color-bg-card);
  border: 1px solid var(--acl-color-border);
  border-radius: var(--acl-border-radius-card, 6px);
  color: inherit;
  cursor: pointer;
}
.acl-content-items__type-name { font-weight: 600; }
.acl-content-items__type-code, .acl-content-items__type-desc, .acl-content-items__empty { color: var(--acl-color-text-muted); }
.acl-content-items__error { color: var(--acl-color-danger-text); margin: 0; }
</style>
