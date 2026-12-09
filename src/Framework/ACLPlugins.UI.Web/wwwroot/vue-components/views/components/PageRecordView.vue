<template>
  <div class="acl-card acl-record-view" style="flex: 1 1 0; min-height: 0; overflow: auto; display: flex; flex-direction: column;">
    <div class="acl-record-toolbar-bar">
      <PageToolbar
        :domain-name="pageTitle"
        :entity-name="dataEntityName"
        :parent-field="parentField"
        :commands="toolbarCommands"
        :command-groups="uiConfig.commandGroups"
        :is-command-disabled="isCommandDisabled"
        :get-icon-class="getIconClass"
        :selected-row-id="selectedRowId"
        :selected-rows="selectedRows"
        @execute-command="executeCommand" />
    </div>
    <EntityFormBody
      :key="'record-form-' + (effectiveRecordId || 'new')"
      v-model="recordData"
      :ui-config="uiConfig"
      :entity-name="dataEntityName"
      :dict-data-cache="dictDataCache"
      :field-errors="recordFieldErrors"
      :is-new="!hasRecordId" />
    <PageChildTabs
      v-if="showChildTabs && hasRecordId"
      :children="tabChildren"
      :parent-id="selectedRowId"
      :parent-entity-name="dataEntityName"
      :master-row="recordData"
      @saved="fetchData(true)" />
  </div>
</template>

<script>
import PageToolbar from './PageToolbar.vue';
import PageChildTabs from './PageChildTabs.vue';
import EntityFormBody from '../EntityFormBody.vue';
import { preloadCommandModules, isCommandDisabled, runCustomCommand, getIconClass } from '../helpers/commandRunner.js';
import { isPresentId, entityIdEq, withAttachmentTab, isAttachmentsFlag, prepareEntityPayload } from '../helpers/viewPageMode.js';

export default {
  name: 'PageRecordView',
  components: {
    PageToolbar,
    PageChildTabs,
    EntityFormBody
  },
  props: {
    entityName: {
      type: String,
      required: true
    },
    viewCode: {
      type: String,
      default: null
    },
    recordId: {
      type: [Number, String],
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
    context: {
      type: Object,
      default: () => ({})
    }
  },
  emits: ['row-selected', 'saved'],
  data() {
    return {
      recordData: {},
      recordFieldErrors: {},
      selectedRows: [],
      commandsReady: 0,
      isLoading: false
    };
  },
  computed: {
    dataEntityName() {
      return this.uiConfig.entityName || this.uiConfig.EntityName || this.entityName;
    },
    effectiveViewCode() {
      return this.viewCode || this.uiConfig.viewCode || this.uiConfig.ViewCode || this.entityName;
    },
    isPart() {
      const cfg = this.uiConfig || {};
      return !!(cfg.isPart || cfg.IsPart);
    },
    effectiveRecordId() {
      if (isPresentId(this.recordId)) return String(this.recordId);
      const dataId = this.recordData?.id ?? this.recordData?.Id;
      return isPresentId(dataId) ? String(dataId) : null;
    },
    hasRecordId() {
      return this.effectiveRecordId !== null;
    },
    selectedRowId() {
      return this.effectiveRecordId;
    },
    hasChildren() {
      return !!(this.uiConfig.children && this.uiConfig.children.length > 0);
    },
    showChildTabs() {
      return this.hasChildren || isAttachmentsFlag(this.uiConfig);
    },
    tabChildren() {
      return withAttachmentTab(this.uiConfig.children, isAttachmentsFlag(this.uiConfig));
    },
    isDedicatedRecordView() {
      const cfg = this.uiConfig || {};
      return !!(cfg.isContentView || cfg.IsContentView || cfg.isRecordView || cfg.IsRecordView);
    },
    toolbarCommands() {
      // 详情页没有导出实现。这三个命令留在列表上，这里不显示空操作。
      const listOnly = new Set(['ExportData', 'ExportSelected', 'ExportAll', 'ExportCurrentPage']);
      const cmds = (this.uiConfig.commands || []).filter(c => !listOnly.has(c.builtInAction || c.BuiltInAction));
      if (this.isDedicatedRecordView) return cmds;
      const hide = new Set(['AddRow', 'EditRow', 'DeleteRow', 'OpenRecordView', 'ImportData']);
      const filtered = cmds.filter(c => !hide.has(c.builtInAction || c.BuiltInAction));
      if (!filtered.some(c => (c.builtInAction || c.BuiltInAction) === 'SaveData')) {
        filtered.unshift({
          code: `${this.dataEntityName}_Save`,
          label: '保存',
          builtInAction: 'SaveData',
          appearance: 'accent'
        });
      }
      return filtered;
    },
    pageTitle() {
      const urlParams = typeof window !== 'undefined' && window.location ? new URLSearchParams(window.location.search) : null;
      const explicitTitle = urlParams?.get('title');
      if (explicitTitle) {
        return explicitTitle;
      }
      const base = this.uiConfig.domainName || this.dataEntityName;
      if (!this.hasRecordId) {
        return `新增 - ${base}`;
      }
      return `修改 - ${base}`;
    }
  },
  watch: {
    recordId(next) {
      if (!isPresentId(next)) this.recordData = {};
      this.fetchData(true);
    },
    context: {
      deep: true,
      handler(next, prev) {
        if (JSON.stringify(next || {}) === JSON.stringify(prev || {})) return;
        this.fetchData(true);
      }
    }
  },
  async mounted() {
    await preloadCommandModules(this.uiConfig?.commands);
    this.commandsReady++;
    await this.fetchData();
  },
  methods: {
    getIconClass(builtInAction) {
      return getIconClass(builtInAction);
    },
    emptyRecordData() {
      const rec = {};
      if (this.isPart && this.hasRecordId) {
        const id = this.recordId;
        rec.Id = id;
        rec.id = String(id);
      }
      const ctx = this.context || {};
      const pf = this.parentField || ctx.parentField || ctx.ParentField;
      const pid = this.parentId ?? ctx.parentId ?? ctx.ParentId;
      if (pf && isPresentId(pid)) {
        rec[pf] = pid;
        rec[pf.charAt(0).toLowerCase() + pf.slice(1)] = pid;
      }
      const props = this.uiConfig.detailProperties || this.uiConfig.DetailProperties || this.uiConfig.listProperties || this.uiConfig.ListProperties || this.uiConfig.properties || this.uiConfig.Properties || [];
      props.forEach(p => {
        const propName = p.propertyName || p.PropertyName;
        if (!propName) return;
        const hasDef = p.hasDefaultValue || p.HasDefaultValue;
        const defVal = p.defaultValue !== undefined ? p.defaultValue : p.DefaultValue;
        if (hasDef && defVal !== undefined) rec[propName] = defVal;
      });
      rec.isNew = true;
      return rec;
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
    formatSaveError(api, statusText) {
      const fieldErrors = api?.errors;
      if (fieldErrors && Object.keys(fieldErrors).length > 0) {
        return Object.values(fieldErrors).flat().join('\n');
      }
      return api?.message || statusText;
    },
    getCommandContext() {
      return {
        parentField: this.parentField,
        parentId: this.parentId,
        selectedRowId: this.selectedRowId,
        selectedRows: this.selectedRows,
        currentRow: this.recordData,
        entityName: this.dataEntityName,
        viewCode: this.effectiveViewCode,
        pageCode: this.uiConfig.pageCode || this.uiConfig.PageCode || '',
        view: this.uiConfig,
        context: this.context,
        domainName: this.uiConfig.domainName || '',
        refresh: async (force) => {
          await this.fetchData(force !== false);
          this.$emit('saved');
        },
        $toast: this.$toast,
        $dialog: this.$dialog
      };
    },
    isCommandDisabled(cmd) {
      void this.commandsReady;
      return isCommandDisabled(cmd, this.getCommandContext());
    },
    async executeCommand(cmd) {
      if (cmd.builtInAction === 'SaveData') {
        await this.saveRecord();
        return;
      }
      try {
        await runCustomCommand(cmd, this.getCommandContext());
      } catch (err) {
        const message = err?.message || '命令执行失败';
        if (this.$toast?.error) this.$toast.error(message);
        else if (window.HostUI?.showError) window.HostUI.showError(message);
      }
    },
    async tryFillBillNo(record) {
      const api = window.AclBillNo;
      if (!api || typeof api.tryFill !== 'function') {
        if (this.uiConfig?.hasNumberRule || this.uiConfig?.HasNumberRule) {
          this.$toast?.warning('单号生成脚本未加载，请刷新页面');
        }
        return;
      }
      const result = await api.tryFill(record, this.uiConfig, this.dataEntityName);
      if (result && !result.ok && result.message) {
        this.$toast?.warning(result.message);
      }
    },
    async fetchData(forceRefresh = false) {
      if (!this.hasRecordId) {
        this.recordData = this.emptyRecordData();
        await this.tryFillBillNo(this.recordData);
        this.recordFieldErrors = {};
        return;
      }
      this.isLoading = true;
      try {
        let url = `/api/data/${this.dataEntityName}/list`;
        const filterParts = [entityIdEq('Id', this.effectiveRecordId)];
        const params = new URLSearchParams();
        params.append('filter', filterParts.join(' and '));
        params.append('pageIndex', '1');
        params.append('pageSize', '1');
        if (this.effectiveViewCode) params.append('viewCode', this.effectiveViewCode);
        url += `?${params.toString()}`;

        const res = await fetch(url);
        const api = await window.AclApi.readApi(res);
        if (api.ok) {
          const raw = api.data;
          let list = [];
          if (Array.isArray(raw)) {
            list = raw;
          } else if (raw && (Array.isArray(raw.items) || Array.isArray(raw.Items))) {
            list = raw.items || raw.Items;
          }
          if (list.length > 0) {
            const r = list[0];
            const row = {
              ...r,
              id: r.id != null ? String(r.id) : (r.Id != null ? String(r.Id) : undefined)
            };
            for (const k of Object.keys(r)) {
              const p = k.charAt(0).toUpperCase() + k.slice(1);
              const c = k.charAt(0).toLowerCase() + k.slice(1);
              if (!(p in row)) row[p] = r[k];
              if (!(c in row)) row[c] = r[k];
            }
            this.recordData = row;
            this.$emit('row-selected', { id: String(row.id ?? row.Id ?? ''), row: this.recordData });
          } else {
            this.recordData = this.emptyRecordData();
          }
        } else {
          this.$toast?.error(api.message || `数据加载失败 (${res.status})`);
          this.recordData = this.emptyRecordData();
        }
      } catch (err) {
        console.error('Fetch record data failed:', err);
        this.$toast?.error('网络请求异常，数据加载失败');
        this.recordData = this.emptyRecordData();
      } finally {
        this.isLoading = false;
      }
    },
    async saveRecord() {
      const record = prepareEntityPayload(JSON.parse(JSON.stringify(this.normalizeRecordPayload(this.recordData))));
      const qs = this.effectiveViewCode ? `?viewCode=${encodeURIComponent(this.effectiveViewCode)}` : '';
      try {
        const res = await fetch(`/api/data/${this.dataEntityName}/save${qs}`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(record)
        });
        const api = await window.AclApi.readApi(res);
        if (api.ok) {
          this.recordFieldErrors = {};
          this.$toast?.success('保存成功');
          const savedData = api.data || {};
          const savedId = savedData.id ?? savedData.Id ?? record.id ?? record.Id;
          if (savedId && !this.hasRecordId) {
            this.recordData = {
              ...this.recordData,
              ...savedData,
              id: String(savedId),
              Id: String(savedId)
            };
            const editTitle = `修改 - ${this.uiConfig.domainName || this.dataEntityName}`;
            const newUrl = `/view/${this.effectiveViewCode}?id=${encodeURIComponent(String(savedId))}&title=${encodeURIComponent(editTitle)}`;
            if (window.HostUI && typeof window.HostUI.navigateTo === 'function') {
              window.HostUI.navigateTo(newUrl);
            } else if (window.history && window.history.replaceState) {
              window.history.replaceState(null, '', newUrl);
            }
          } else {
            await this.fetchData(true);
          }
          this.$emit('saved');
          return;
        }
        this.recordFieldErrors = api.errors || {};
        this.$toast?.error(this.formatSaveError(api, res.statusText) || '保存失败');
      } catch (e) {
        this.$toast?.error('保存失败: ' + (e.message || e));
      }
    },
  }
};
</script>

<style scoped>
.acl-record-view {
  padding: 8px 12px;
  gap: 12px;
  box-sizing: border-box;
  background-color: var(--acl-color-bg-card, #ffffff);
}

.acl-record-toolbar-bar {
  width: 100%;
  padding-bottom: 6px;
  border-bottom: 1px solid var(--acl-color-border-light, #e2e8f0);
}
</style>
