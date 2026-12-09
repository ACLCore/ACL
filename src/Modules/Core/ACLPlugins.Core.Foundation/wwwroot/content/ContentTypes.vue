<template>
  <div class="acl-content-admin">
    <div class="acl-content-admin__header">
      <span class="acl-content-admin__title">{{ t('模型定义') }}</span>
    </div>

    <p v-if="error" class="acl-content-admin__hint">{{ error }}</p>
    <div v-else class="acl-content-admin__body">
      <div class="acl-content-admin__nav">
        <AclTreeNav
          :title="t('模型目录')"
          :count="typeCount"
          :nodes="nodes"
          :selected-key="selectedKey"
          @select="selectNode">
          <template #header-actions>
            <fluent-button
              v-if="page.can('AddGroup')"
              appearance="transparent"
              class="acl-action-btn"
              :title="t('新增分组')"
              @click="executePageAction({ code: 'AddGroup' })">
              <iconify-icon slot="start" icon="fluent:folder-add-16-regular"></iconify-icon>
              {{ t('新增分组') }}
            </fluent-button>
          </template>
          <template v-if="footerGroupCommands.length > 0" #footer>
            <PageToolbar :commands="footerGroupCommands" :get-icon-class="command => command.icon"
              @execute-command="executePageAction" />
          </template>
        </AclTreeNav>
      </div>

      <div class="acl-content-admin__panel">
        <template v-if="!selected || selected.kind === 'group'">
          <div class="acl-content-admin__banner">
            <div>
              <span class="acl-content-admin__title">{{ modelTitle }}</span>
              <span class="acl-content-admin__subtitle">{{ modelSubtitle }}</span>
            </div>
          </div>
          <div class="acl-content-admin__table">
            <PageListView
              ref="definitionList"
              :key="'models:' + modelScope"
              entity-name="ContentTypes"
              view-code="ContentTypes.Models"
              :ui-config="modelListConfig"
              :load-rows="loadModels"
              :save-changes="events.saveModels"
              :execute-action="executePageAction"
              :create-row="createModelRow"
              :can-edit-row="canEditModel"
              custom-table-id="contenttypes_models"
              />
          </div>
        </template>

        <template v-else>
          <div class="acl-content-admin__banner">
            <div class="acl-content-admin__identity">
              <span class="acl-content-admin__title">{{ selected.title }}</span>
              <span class="acl-code-badge">{{ selected.code }}</span>
              <span class="acl-content-admin__subtitle">{{ t('归属：{0}', selectedTypePath) }}</span>
            </div>
          </div>
          <div class="acl-content-admin__tabs" role="tablist">
            <button type="button" role="tab" class="acl-content-admin__tab" :class="{ 'is-active': detailTab === 'data' }" :aria-selected="detailTab === 'data'" @click="selectDetailTab('data')">{{ t('模型数据') }}</button>
            <button type="button" role="tab" class="acl-content-admin__tab" :class="{ 'is-active': detailTab === 'fields' }" :aria-selected="detailTab === 'fields'" @click="selectDetailTab('fields')">{{ t('字段定义') }} ({{ selectedFieldCount }})</button>
          </div>
          <div v-if="detailTab === 'data'" class="acl-content-admin__table">
            <ContentItems :content-type="selected.typeName" embedded />
          </div>
          <div v-else class="acl-content-admin__table">
            <PageListView
              ref="definitionList"
              :key="'fields:' + selected.typeName"
              entity-name="ContentTypes"
              view-code="ContentTypes.Fields"
              :ui-config="fieldListConfig"
              :load-rows="loadFieldsRows"
              :context="{ contentType: selected.typeName }"
              :save-changes="events.saveFields"
              :execute-action="executePageAction"
              :create-row="createFieldRow"
              :can-edit-row="canEditField"
              custom-table-id="contenttypes_fields"
              @row-selected="currentField = $event.row" />
          </div>
        </template>
      </div>
    </div>
  </div>
</template>

<script>
import { confirmLeave } from '/_content/ACLPlugins.Core/vue-components/helpers/pendingChanges.js';
import AclTreeNav from '/_content/ACLPlugins.Core/vue-components/AclTreeNav.vue';
import ContentItems from '/_content/ACLPlugins.Core.Foundation/content/ContentItems.vue';
import PageToolbar from '/_content/ACLPlugins.Core/vue-components/views/components/PageToolbar.vue';
import PageListView from '/_content/ACLPlugins.Core/vue-components/views/components/PageListView.vue';
import { contentGet } from '/_content/ACLPlugins.Core.Foundation/content/contentApi.js';
import {
  modelColumns,
  fieldColumns,
  newModelRow,
  newFieldRow
} from '/_content/ACLPlugins.Core.Foundation/content/contentTypesFields.js';

import { createPageActions } from '/_content/ACLPlugins.Core/vue-components/helpers/pageActions.js';
import { definitionListConfig } from './contentTypesTable.js';
import { createContentTypesActions } from './contentTypesActions.js';

const SYS = '系统参数';

export default {
  name: 'ContentTypes',
  props: {
    commands: { type: Object, default: () => ({}) }
  },
  components: { AclTreeNav, ContentItems, PageListView, PageToolbar },
  data() {
    const params = new URLSearchParams(window.location.search);
    const page = createPageActions(this);
    return {
      page,
      events: createContentTypesActions(this, page),
      saveCommand: '',
      error: '',
      loading: false,
      typeCount: 0,
      systemParamCategory: SYS,
      nodes: [],
      types: [],
      groupOptions: [],
      fieldTypeOptions: [],
      selected: null,
      selectedKey: null,
      currentField: null,
      detailTab: params.get('tab') === 'fields' ? 'fields' : 'data',
      queryGroup: params.get('group') || '',
      queryType: params.get('type') || '',
      appliedQuery: false
    };
  },
  computed: {
    groupCommands() {
      const keys = ['AddGroup'];
      if (this.canRenameGroup) keys.push('EditGroup');
      if (this.canRemoveGroup) keys.push('DeleteGroup');
      return keys.filter(key => this.page.can(key)).map(key => {
        const binding = this.commands[key];
        if (!binding) throw new Error(`页面动作 ${key} 缺少命令声明`);
        return { code: key, label: binding.label, icon: binding.icon };
      });
    },
    footerGroupCommands() {
      const keys = [];
      if (this.canRenameGroup) keys.push('EditGroup');
      if (this.canRemoveGroup) keys.push('DeleteGroup');
      return keys.filter(key => this.page.can(key)).map(key => {
        const binding = this.commands[key];
        if (!binding) throw new Error(`页面动作 ${key} 缺少命令声明`);
        return { code: key, label: binding.label, icon: binding.icon };
      });
    },
    modelListConfig() {
      return definitionListConfig(this.page, this.commands, 'models', this.modelTitle, this.modelColumnDefs, []);
    },
    fieldListConfig() {
      return definitionListConfig(this.page, this.commands, 'fields', this.t('字段定义'), this.fieldColumnDefs, ['ConfigureField']);
    },
    modelRows() {
      if (!this.selected || this.selected.kind !== 'group') return this.types;
      return this.types.filter(row => this.matchesGroup(row, this.selected));
    },
    modelScope() {
      return this.selected && this.selected.kind === 'group' ? this.selected.key : 'all';
    },
    modelTitle() {
      return this.selected && this.selected.kind === 'group' ? this.t(this.selected.title) : this.t('全部数据模型');
    },
    modelSubtitle() {
      const count = this.selected && this.selected.kind === 'group' ? this.modelRows.length : this.types.length;
      return this.selected && this.selected.kind === 'group'
        ? this.t('目录包含 {0} 个模型', count)
        : this.t('共 {0} 个模型', count);
    },
    modelColumnDefs() {
      return modelColumns(this.groupOptions, this.page.can('Add') || this.page.can('Edit'));
    },
    fieldColumnDefs() {
      return fieldColumns(this.fieldTypeOptions, this.page.can('AddField') || this.page.can('EditField'));
    },
    selectedFieldCount() {
      return this.types.find(row => row.name === this.selected?.typeName)?.fieldsCount ?? 0;
    },
    selectedTypePath() {
      if (!this.selected || this.selected.kind !== 'type') return '';
      const row = this.types.find(item => item.name === this.selected.typeName);
      return row && row.categoryPath ? row.categoryPath : this.t('(根目录)');
    },
    groupParentCode() {
      if (!this.selected || this.selected.kind !== 'group') return '';
      if (this.isSystemParamRoot(this.selected)) return this.systemParamCategory;
      return '';
    },
    canRenameGroup() {
      return !!(this.selected && this.selected.kind === 'group' && this.selected.code && !this.isSystemParamRoot(this.selected));
    },
    canRemoveGroup() {
      return this.canRenameGroup;
    }
  },
  mounted() {
    this.onRefresh = async () => { if (await this.confirmLeaveList()) await this.reload(); };
    document.addEventListener('acl:refresh-entity-table', this.onRefresh);
    this.reload(null);
  },
  beforeUnmount() {
    document.removeEventListener('acl:refresh-entity-table', this.onRefresh);
  },
  methods: {
    canEditModel(row) { return this.page.can(row?.isNew ? 'Add' : 'Edit'); },
    canEditField(row) { return this.page.can(row?.isNew ? 'AddField' : 'EditField'); },
    async loadModels() { return { items: this.modelRows, total: -1 }; },
    async loadFieldsRows({ context }) {
      const rows = await contentGet('/api/content/definition/fields?contentType=' + encodeURIComponent(context.contentType));
      if (!Array.isArray(rows)) throw new Error('字段接口必须返回数组');
      return { items: rows.map(row => ({ ...row, id: row.key, isNew: false })), total: -1 };
    },
    confirmLeaveList() { return confirmLeave(this.$el); },
    async selectDetailTab(tab) {
      if (tab === this.detailTab || !await this.confirmLeaveList()) return;
      this.detailTab = tab;
    },
    async executePageAction(command) {
      if (['AddGroup', 'EditGroup', 'DeleteGroup'].includes(command.code)) {
        if (!await this.confirmLeaveList()) return;
      } else if (this.$refs.definitionList?.hasPendingChanges()) {
        this.$toast.warning('请先保存列表修改，再执行此操作');
        return;
      }
      switch (command.code) {
        case 'AddGroup': return this.events.createGroup(this.groupParentCode);
        case 'EditGroup': return this.events.renameGroup();
        case 'DeleteGroup': return this.events.removeGroup();
        case 'ConfigureField': return this.events.configureField();
        default: throw new Error(`未知的模型定义动作 ${command.code}`);
      }
    },
    isSystemParamRoot(node) {
      return node && node.kind === 'group' && !node.parentKey && node.code === this.systemParamCategory;
    },
    isParamFolder(node) {
      return node && node.kind === 'group' && node.parentKey === 'group:' + this.systemParamCategory;
    },
    matchesGroup(row, node) {
      if (!node.code) return !row.category && !row.group;
      if (this.isParamFolder(node)) return row.category === this.systemParamCategory && row.group === node.code;
      if (node.code === this.systemParamCategory) return row.category === this.systemParamCategory;
      return row.category === node.code;
    },
    presetGroupKey() {
      const node = this.selected;
      if (!node || node.kind !== 'group') return '';
      if (this.isParamFolder(node)) return 'sysparam:' + node.code;
      if (node.code === this.systemParamCategory) return 'sysparam:root';
      if (node.code) return 'group:' + node.code;
      return '';
    },
    createModelRow() {
      return newModelRow(this.presetGroupKey());
    },
    createFieldRow() {
      if (!this.selected || this.selected.kind !== 'type') return null;
      const first = (this.fieldTypeOptions[0] && this.fieldTypeOptions[0].value) || 'TextField';
      return newFieldRow(this.selected.typeName, first);
    },
    async reload(keepKey) {
      this.loading = true;
      this.error = '';
      try {
        const data = await contentGet('/api/content/definition/catalog');
        this.saveCommand = data.saveCommand;
        this.nodes = (data.nodes || []).map(n => ({ ...n, title: this.t(n.title) }));
        this.types = (data.types || []).map(row => ({ ...row, id: row.name, isNew: false }));
        this.typeCount = data.typeCount ?? this.types.length;
        this.systemParamCategory = data.systemParamCategory || SYS;
        this.groupOptions = data.groupOptions || [];
        this.fieldTypeOptions = data.fieldTypeOptions || [];
        if (keepKey === undefined) keepKey = this.selectedKey;
        if (!this.appliedQuery) {
          this.appliedQuery = true;
          if (!keepKey && this.queryType) keepKey = 'type:' + this.queryType;
          if (!keepKey && this.queryGroup) keepKey = 'group:' + this.queryGroup;
        }
        const next = keepKey ? this.nodes.find(node => node.key === keepKey) : null;
        this.selected = next || null;
        this.selectedKey = next ? next.key : null;
        this.currentField = null;
        await this.$nextTick();
        await this.$refs.definitionList?.fetchData(true);
      } catch (err) {
        this.error = err.message || '加载失败';
      } finally {
        this.loading = false;
      }
    },
    async selectNode(node) {
      if (node.key === this.selectedKey || !await this.confirmLeaveList()) return;
      this.selected = node;
      this.selectedKey = node.key;
      this.currentField = null;
      // key 切换时新列表自行加载；旧请求只属于已卸载的列表。
    }
  }
};
</script>

<style>
.acl-content-admin {
  height: 100%;
  width: 100%;
  min-width: 0;
  display: flex;
  flex-direction: column;
  padding: 10px;
  gap: 10px;
  box-sizing: border-box;
  overflow: hidden;
  background: var(--acl-color-bg-page);
  font-family: var(--acl-font-family);
  color: var(--acl-color-text-primary);
  font-size: var(--acl-font-size-base, 12px);
}
.acl-content-admin__header, .acl-content-admin__banner {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  min-width: 0;
  padding-bottom: 6px;
  border-bottom: 1px solid var(--acl-color-border);
}
.acl-content-admin__title { font-weight: 600; }
.acl-content-admin__subtitle { margin-left: 8px; color: var(--acl-color-text-muted); }
.acl-content-admin__identity { display: flex; align-items: baseline; gap: 8px; min-width: 0; }
.acl-code-badge {
  display: inline-block;
  padding: 1px 6px;
  font-size: var(--acl-font-size-sm, 11px);
  font-family: var(--acl-font-family-mono, monospace);
  background: var(--acl-color-bg-hover);
  color: var(--acl-color-primary);
  border: 1px solid var(--acl-color-border-light);
  border-radius: var(--acl-btn-border-radius, 4px);
  font-weight: 500;
}
.acl-content-admin__body {
  flex: 1;
  display: grid;
  grid-template-columns: 280px minmax(0, 1fr);
  gap: 10px;
  min-width: 0;
  min-height: 0;
}
.acl-content-admin__nav, .acl-content-admin__panel, .acl-content-admin__table {
  min-width: 0;
  min-height: 0;
}
.acl-content-admin__nav { display: flex; flex-direction: column; }
.acl-content-admin__panel {
  background: var(--acl-color-bg-card);
  border: 1px solid var(--acl-color-border);
  border-radius: var(--acl-border-radius-card, 6px);
  display: flex;
  flex-direction: column;
  overflow: hidden;
  padding: 10px;
  gap: 8px;
}
.acl-content-admin__table { flex: 1; display: flex; flex-direction: column; }
.acl-content-admin__table > * { flex: 1; min-height: 0; }
.acl-content-admin__tabs {
  display: flex;
  align-items: stretch;
  gap: 2px;
  height: 32px;
  margin: 0 -10px;
  padding: 0 8px;
  border-bottom: 1px solid var(--acl-color-border-light, var(--acl-color-border));
}
.acl-content-admin__tab {
  height: 100%;
  padding: 0 14px;
  border: 0;
  border-bottom: 2px solid transparent;
  background: transparent;
  color: var(--acl-color-text-secondary);
  font-family: var(--acl-font-family);
  font-size: var(--acl-font-size-base, 12px);
  font-weight: 500;
  cursor: pointer;
}
.acl-content-admin__tab.is-active {
  color: var(--acl-color-primary);
  font-weight: 600;
  border-bottom-color: var(--acl-color-primary);
  background: var(--acl-color-bg-card);
}
.acl-content-admin__hint { color: var(--acl-color-text-muted); margin: 0; }
</style>
