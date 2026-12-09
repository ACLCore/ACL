<template>
  <Teleport to="body">
    <AclDialog
      :visible="visible"
      :show-header="false"
      :show-footer="false"
      :body-fixed="true"
      dialog-id="generic-entity-form-dialog"
      :title="dialogAction + ' ' + (uiConfig.domainName || uiConfig.entityName)"
      :width="computedDialogWidth"
      :height="computedDialogHeight"
      max-height="88vh"
      :data-acl-module="moduleCode"
      :data-acl-view-class="pageViewClass"
      :data-acl-entity="uiConfig.entityName || entityName"
      :data-acl-form-action="isNew ? 'Create' : 'Edit'"
      @close="closeModal">
      <div v-if="visible" class="acl-form-dialog-panel">
        
        <!-- Header -->
        <div class="acl-form-dialog-header">
          <div class="acl-form-dialog-title-wrap">
            <h2 class="acl-form-dialog-title">
              {{ dialogAction }} {{ uiConfig.domainName || uiConfig.entityName }}
            </h2>
          </div>
          <fluent-button appearance="transparent" class="acl-form-dialog-close" aria-label="关闭" @click="closeModal">
            <iconify-icon icon="fluent:dismiss-16-regular"></iconify-icon>
          </fluent-button>
        </div>

        <!-- Form Body -->
        <div class="acl-form-dialog-body" :inert="isInitializing || isSaving" :class="{ 'is-scroll-suppressed': suppressFormScroll }">
          <EntityFormBody
            :key="'modal-form-' + formEpoch"
            v-model="formData"
            :ui-config="uiConfig"
            :entity-name="entityName"
            :dict-data-cache="dictDataCache"
            :field-errors="fieldErrors"
            :is-new="isNew"
            :on-field-input="setFieldValue" />

          <!-- 子表跟模块页主表同一套：左侧页签、工具栏贴在表上、底栏记条数。 -->
          <div v-if="visibleFormChildren.length > 0" class="acl-form-sub-tables">
            <div v-if="visibleFormChildren.length > 1" class="acl-form-sub-tabbar">
              <button
                v-for="(child, idx) in visibleFormChildren"
                :key="childPropName(child) || idx"
                type="button"
                :class="['acl-form-sub-tab', { 'is-active': activeChildTab === idx }]"
                @click="activeChildTab = idx">
                {{ childLabel(child) }}
              </button>
            </div>
            <div
              v-for="(child, idx) in visibleFormChildren"
              v-show="activeChildTab === idx"
              :key="'panel-' + (childPropName(child) || idx)"
              class="acl-form-local-child">
              <AclTable
                :data="childRowsOf(child)"
                :columns="childColumnsOf(child)"
                :entity-name="childEntityNameOf(child)"
                :show-seq="true"
                :show-checkbox="!isView"
                :row-drag="childAllowsRowDrag(child)"
                :show-pager="false"
                :schema-editable="true"
                key-field="id"
                @selection-change="(e) => onChildSelection(child, e)"
                @row-dragend="(e) => onChildRowDragEnd(child, e)">
                <template #toolbar>
                  <div class="acl-form-sub-toolbar">
                    <h3 class="acl-form-sub-title">{{ childLabel(child) }}</h3>
                    <div v-if="!isView" class="acl-form-sub-actions">
                      <fluent-button
                        v-for="cmd in childStageCommands(child)"
                        :key="cmd.code"
                        appearance="transparent"
                        class="acl-action-btn"
                        @click="runStageCommand(child, cmd)">
                        <iconify-icon slot="start" :icon="getIconClass(cmd)"></iconify-icon>
                        {{ cmd.label || cmd.Label || cmd.name || cmd.code }}
                      </fluent-button>
                      <fluent-button
                        v-if="childStageCommands(child).length === 0"
                        appearance="transparent"
                        class="acl-action-btn"
                        @click="addChildRow(child)">
                        <iconify-icon slot="start" icon="fluent:add-16-regular"></iconify-icon>
                        {{ t('新增') }}
                      </fluent-button>
                      <fluent-button appearance="transparent" class="acl-action-btn btn-delete" @click="removeChildRows(child)">
                        <iconify-icon slot="start" icon="fluent:delete-16-regular"></iconify-icon>
                        {{ t('删除') }}
                      </fluent-button>
                    </div>
                    <span v-if="childLoading[childPropName(child)]" class="acl-form-local-child-hint">{{ t('加载中...') }}</span>
                  </div>
                </template>
              </AclTable>
              <div class="acl-form-sub-footer">{{ t('共 {0} 条记录', childRowsOf(child).length) }}</div>
            </div>
          </div>
        </div>

        <!-- Footer -->
        <div class="acl-form-dialog-footer">
          <fluent-button appearance="secondary" @click="closeModal">{{ isView ? t('关闭') : t('取消') }}</fluent-button>
          <fluent-button v-if="!isView" appearance="primary" :disabled="isSaving || isInitializing" @click="!(isSaving || isInitializing) && (saveForm($event))">{{ t('确定') }}</fluent-button>
        </div>
        
      </div>
    </AclDialog>
  </Teleport>
</template>

<script>
import { markSelectionCollectionEdited, clearDependentSelections } from '../helpers/selectionDependencies.js';
import AclDialog from '/_content/ACLPlugins.Core/vue-components/AclDialog.vue';
import { registerPendingChanges, confirmLeave } from '../helpers/pendingChanges.js';
import EntityFormBody from './EntityFormBody.vue';
import AclTable from '/_content/ACLPlugins.Core/vue-components/AclTable.vue';
import { loadEntityChildRows } from './helpers/entityListData.js';
import { normalizeTableColumn, coerceIfSafeNumber, buildRow, collectSelectionAliases } from '/_content/ACLPlugins.Core/vue-components/views/helpers/columnSchema.js';
import { preloadCommandModules, getCommandModule, runCustomCommand, getIconClass } from '/_content/ACLPlugins.Core/vue-components/views/helpers/commandRunner.js';
import { pickField, persistedRowId, entityIdEq, prepareEntityPayload, newRowPositionOf, sortOrderForInsertedRow } from '/_content/ACLPlugins.Core/vue-components/views/helpers/viewPageMode.js';


export default {
  name: 'EntityFormModal',
  emits: ['update:visible', 'saved'],
  components: {
    AclDialog,
    EntityFormBody,
    AclTable
  },
  props: {
    visible: { type: Boolean, default: false },
    entityName: { type: String, required: true },
    uiConfig: { type: Object, required: true },
    initialData: { type: Object, default: () => ({}) }
  },
  data() {
    return {
      formData: {},
      isSaving: false,
      isInitializing: false,
      savedSnapshot: null,
      isNew: false,
      isView: false,
      dictDataCache: {},
      // 服务端返回的字段级校验错误：{ 字段名: [消息] }
      fieldErrors: {},
      // 取消 ConfirmOnChange 时递增，强制重挂载字段控件以回显旧值
      formEpoch: 0,
      childUiByProp: {},
      childSelection: {},
      childLoading: {},
      childLoadFailed: false,
      activeChildTab: 0,
    }
  },
  mounted() {
    this.unregisterPending = registerPendingChanges({ element: this.$el,
      hasChanges: () => this.visible && !this.isView && this.savedSnapshot !== null && JSON.stringify(this.formData) !== this.savedSnapshot,
      isSaving: () => this.visible && this.isSaving,
      discard: () => { this.savedSnapshot = JSON.stringify(this.formData); this.$emit('update:visible', false); } });
  },
  beforeUnmount() { this.unregisterPending?.(); },
  computed: {
    computedGridColumns() {
      // 后端约定输出 CSS；此处兜底规范化别名（* / Auto / 纯数字）
      const raw = this.uiConfig
        && (this.uiConfig.columnDefinitions || this.uiConfig.ColumnDefinitions);
      if (raw) {
        return this.normalizeGridTemplate(raw);
      }
      const cols = this.uiConfig.formColumns || this.uiConfig.FormColumns || 2;
      return `repeat(${cols}, 1fr)`;
    },
    computedDialogWidth() {
      if (this.uiConfig && (this.uiConfig.dialogWidth || this.uiConfig.DialogWidth)) {
        return this.uiConfig.dialogWidth || this.uiConfig.DialogWidth;
      }
      return '840px'; // 默认 3 列弹窗黄金宽度
    },
    computedDialogHeight() {
      if (this.uiConfig && (this.uiConfig.dialogHeight || this.uiConfig.DialogHeight)) {
        return this.uiConfig.dialogHeight || this.uiConfig.DialogHeight;
      }
      return 'auto';
    },
    suppressFormScroll() {
      const h = this.computedDialogHeight;
      return !!(h && h !== 'auto');
    },
    dialogAction() {
      if (this.isView) return this.t('查看');
      const label = this.uiConfig?.actionLabel || this.uiConfig?.ActionLabel;
      if (label) return this.t(label);
      return this.isNew ? this.t('新增') : this.t('编辑');
    },
    moduleCode() {
      return this.uiConfig?.moduleCode || this.uiConfig?.ModuleCode || (this.uiConfig?.moduleKey ? `ACLPlugins.${this.uiConfig.moduleKey}` : '') || '';
    },
    pageViewClass() {
      return this.uiConfig?.pageViewClass || this.uiConfig?.PageViewClass || '';
    },
    /** 新增时，必须先保存主记录才能维护的子表不显示，避免空表和「请先保存」提示。 */
    visibleFormChildren() {
      const children = this.dialogChildren();
      if (!this.isNew) return children;
      return children.filter(child => !this.childAddRequiresSavedParent(child));
    },
    computedFormProps() {
      const rawProps = this.uiConfig.detailProperties || [];
      const auditNames = new Set(['createdby', 'createdat', 'updatedby', 'updatedat', 'isdeleted', 'deletedat', 'deletedby']);
      return rawProps.filter(p => {
        const name = (p.propertyName || p.PropertyName || '').toLowerCase();
        return !auditNames.has(name);
      });
    },
    // 字段名 → 中文标题，供"请先选择供应商"这类联动提示使用
    fieldLabels() {
      const labels = {};
      const all = [
        ...(this.uiConfig.detailProperties || []),
        ...(this.uiConfig.properties || []),
        ...(this.uiConfig.queryProperties || [])
      ];
      all.forEach(p => {
        const name = p.propertyName || p.PropertyName;
        if (!name) return;
        const label = p.label || p.Label || name;
        labels[name] = label;
        const camel = name.charAt(0).toLowerCase() + name.slice(1);
        labels[camel] = label;
      });
      return labels;
    },
    /** 注入 isNew 与 isView，供 __isNew / PersistenceStatus 改写规则求值 */
    formDataWithMeta() {
      return { ...this.formData, isNew: this.isNew, isView: this.isView };
    },
    computedFields() {
      return this.uiConfig.computedFields || this.uiConfig.ComputedFields || [];
    }
  },
  watch: {
    formData: {
      deep: true,
      handler(val) {
        if (!window.AclUiRules || !val) return;
        window.AclUiRules.applyComputedFields(
          this.computedFields,
          val,
          { isNew: this.isNew, isView: this.isView }
        );
      }
    },
    visible: {
      immediate: true,
      async handler(newVal) {
        if (!newVal) return;
        this.isInitializing = true;
        this.savedSnapshot = null;
        try {
          this.formData = JSON.parse(JSON.stringify(this.initialData));
          const hasId = !!persistedRowId(this.formData);
          this.isView = this.initialData?.isView === true || this.formData?.isView === true;
          this.isNew = !this.isView && (this.initialData?.isNew === true || this.formData.isNew === true || !hasId);
          this.fieldErrors = {};
          this.activeChildTab = 0;
          this.applyDefaultValues();
          await this.loadDictionaries();
          await this.loadChildUi();
          await this.$nextTick();
          this.savedSnapshot = JSON.stringify(this.formData);
        } finally {
          this.isInitializing = false;
        }
      }
    }
  },
  methods: {
    /** 兜底：别名 * / Auto / 纯数字 → CSS grid-template-columns */
    normalizeGridTemplate(raw) {
      if (!raw || typeof raw !== 'string') return raw;
      return raw.split(/\s+/).filter(Boolean).map(token => {
        if (token === '*') return '1fr';
        const star = token.match(/^(\d+(\.\d+)?)\*$/);
        if (star) return star[1] + 'fr';
        if (/^auto$/i.test(token)) return 'auto';
        if (/^\d+(\.\d+)?$/.test(token)) return token + 'px';
        return token;
      }).join(' ');
    },
    getItemStyle(prop) {
      if (!prop) return {};
      const style = {};
      const row = prop.row || prop.Row;
      const col = prop.column || prop.Column || prop.col || prop.Col;
      const colSpan = prop.colSpan || prop.ColSpan || ((prop.editorType === 'Memo' || prop.EditorType === 'Memo') ? 2 : 1);
      const rowSpan = prop.rowSpan || prop.RowSpan || 1;

      if (row) {
        style.gridRow = `${row} / span ${rowSpan}`;
      } else if (rowSpan > 1) {
        style.gridRow = `span ${rowSpan}`;
      }

      if (col) {
        style.gridColumn = `${col} / span ${colSpan}`;
      } else {
        style.gridColumn = `span ${colSpan}`;
      }
      return style;
    },
    getPropName(prop) {
      if (!prop) return '';
      return prop.propertyName || prop.PropertyName || '';
    },
    ruleContext() {
      return { isNew: this.isNew };
    },
    isPropVisible(prop) {
      if (!window.AclUiRules) return true;
      return window.AclUiRules.isVisible(prop, this.formDataWithMeta, this.ruleContext());
    },
    isPropRequired(prop) {
      if (!this.isPropVisible(prop)) return false;
      if (window.AclUiRules) {
        return window.AclUiRules.isRequired(prop, this.formDataWithMeta, this.ruleContext());
      }
      return !!(prop.isRequired || prop.IsRequired);
    },
    isPropReadonly(prop) {
      if (window.AclUiRules) {
        return window.AclUiRules.isReadonly(prop, this.formDataWithMeta, this.ruleContext());
      }
      if (prop.isReadonly || prop.IsReadonly) return true;
      if (this.isNew) return !!(prop.isReadonlyOnInsert || prop.IsReadonlyOnInsert);
      return !!(prop.isReadonlyOnUpdate || prop.IsReadonlyOnUpdate);
    },
    getFieldValue(prop) {
      const key = this.getPropName(prop);
      if (!key) return '';
      if (this.formData[key] !== undefined) return this.formData[key];
      const camel = key.charAt(0).toLowerCase() + key.slice(1);
      if (this.formData[camel] !== undefined) return this.formData[camel];
      const pascal = key.charAt(0).toUpperCase() + key.slice(1);
      if (this.formData[pascal] !== undefined) return this.formData[pascal];
      return '';
    },
    setFieldValue(prop, val, updates = {}) {
      const key = this.getPropName(prop);
      if (!key) return;
      return this.applyFieldChange(prop, key, val, updates);
    },
    async applyFieldChange(prop, key, val, updates = {}) {
      const record = this.formData;
      const version = this._fieldChangeVersion = (this._fieldChangeVersion || 0) + 1;
      const oldValue = this.getFieldValue(prop);
      const changed = JSON.stringify(oldValue) !== JSON.stringify(val);
      const hasOld = oldValue !== null && oldValue !== undefined && oldValue !== '';
      const message = prop.confirmOnChange || prop.ConfirmOnChange;
      if (message && hasOld && changed) {
        const accepted = await this.confirmChange(message);
        if (record !== this.formData || version !== this._fieldChangeVersion || this.visible === false) return;
        if (!accepted) { this.formEpoch++; return; }
      }
      this.writeField(key, val);
      markSelectionCollectionEdited(this.formData, prop);
      this.clearFieldError(key);
      if (changed) this.clearDependentFields(key);
      for (const [field, value] of Object.entries(updates)) {
        this.writeField(field, value);
        this.clearFieldError(field);
      }
    },
    async confirmChange(message) {
      return window.HostUI?.confirmAsync
        ? !!(await window.HostUI.confirmAsync('确认修改', message)) : window.confirm(message);
    },
    writeField(key, val) {
      const camel = key.charAt(0).toLowerCase() + key.slice(1);
      const pascal = key.charAt(0).toUpperCase() + key.slice(1);
      if (this.formData[camel] !== undefined) this.formData[camel] = val;
      if (this.formData[pascal] !== undefined) this.formData[pascal] = val;
      this.formData[key] = val;
    },
    /** 新建时按元数据注入默认值；已有值不覆盖 */
    applyDefaultValues() {
      if (!this.isNew) return;
      for (const prop of this.computedFormProps) {
        const declared = prop.hasDefaultValue ?? prop.HasDefaultValue;
        if (!declared) continue;

        const current = this.getFieldValue(prop);
        if (current !== '' && current !== null && current !== undefined) continue;

        const key = this.getPropName(prop);
        if (key) this.writeField(key, this.resolveDefaultValue(prop));
      }
    },
    /** @today / @now 这类动态 token 在新建瞬间求值 */
    resolveDefaultValue(prop) {
      const raw = prop.defaultValue ?? prop.DefaultValue ?? null;
      if (typeof raw !== 'string') return raw;

      const now = new Date();
      const pad = n => String(n).padStart(2, '0');
      const date = `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
      if (raw === '@today') return date;
      if (raw === '@now') return `${date} ${pad(now.getHours())}:${pad(now.getMinutes())}:${pad(now.getSeconds())}`;
      return raw;
    },
    /**
     * 上游字段变更后，下游选出来的值可能已不合法，一律清空（含回填的显示字段）。
     * 逐层往下清，cleared 兼作去重与环路保护。
     */
    clearDependentFields(changedField) {
      for (const field of clearDependentSelections(this.formData, this.computedFormProps, changedField)) {
        this.clearFieldError(field);
      }
    },
    getFieldErrors(prop) {
      const key = this.getPropName(prop);
      if (!key) return [];
      const matched = Object.keys(this.fieldErrors)
        .find(k => k.toLowerCase() === key.toLowerCase());
      return matched ? this.fieldErrors[matched] : [];
    },
    clearFieldError(key) {
      const matched = Object.keys(this.fieldErrors)
        .find(k => k.toLowerCase() === String(key).toLowerCase());
      if (!matched) return;
      const next = { ...this.fieldErrors };
      delete next[matched];
      this.fieldErrors = next;
    },
    isEmptyValue(prop, val) {
      if (val === null || val === undefined) return true;
      if (typeof val === 'string' && val.trim() === '') return true;
      const type = (prop.editorType || prop.EditorType || '').toLowerCase();
      const name = this.getPropName(prop);
      if (type === 'lookup' || type === 'lookuppopup' || type === 'remoteselect' || type === 'cascader' || /Id$/i.test(name)) {
        return String(val) === '0';
      }
      return false;
    },
    /** 按 PageView 元数据做必填与声明式校验 */
    validateForm() {
      const errors = {};
      for (const prop of this.computedFormProps) {
        if (!this.isPropVisible(prop)) continue;
        if (this.isPropReadonly(prop)) continue;

        const key = this.getPropName(prop);
        if (!key) continue;
        const val = this.getFieldValue(prop);
        const label = prop.label || prop.Label || key;

        if (this.isPropRequired(prop) && this.isEmptyValue(prop, val)) {
          errors[key] = [this.t('{0}不能为空', label)];
          continue;
        }

        if (window.AclUiRules) {
          const ruleErrors = window.AclUiRules.validateField(
            prop, val, this.formDataWithMeta, this.ruleContext(), 'save'
          );
          if (ruleErrors.length > 0) errors[key] = ruleErrors;
        }
      }
      this.fieldErrors = errors;
      return Object.keys(errors).length === 0;
    },
    async closeModal() {
      if (!await confirmLeave(this.$el)) return;
      this.$emit('update:visible', false);
    },
    async loadDictionaries() {
      const allProps = [
        ...(this.uiConfig.listProperties || []),
        ...(this.uiConfig.detailProperties || []),
        ...(this.uiConfig.properties || [])
      ];
      
      const enumProps = allProps.filter(p => p.editorType === 'Dropdown' || p.editorType === 'Enum' || p.EditorType === 'Dropdown' || p.EditorType === 'Enum');
      for (const prop of enumProps) {
        const propName = prop.propertyName || prop.PropertyName;
        if (!propName) continue;
        const camel = propName.charAt(0).toLowerCase() + propName.slice(1);

        const enumOpts = prop.enumOptions || prop.EnumOptions;
        if (enumOpts && Array.isArray(enumOpts) && enumOpts.length > 0) {
          const opts = enumOpts.map(o => ({
            label: o.label || o.Label || o.name || o.Name || o.key || o.Key || String(o.value ?? o.Value),
            value: o.value !== undefined ? o.value : o.Value,
            key: o.key || o.Key || o.name || o.Name
          }));
          this.dictDataCache[propName] = opts;
          if (camel) this.dictDataCache[camel] = opts;
          continue;
        }

        if (this.dictDataCache[propName]) continue;
        
        const configuredDictCode = prop.dictCode || prop.DictCode;
        if (!configuredDictCode) continue;

        try {
          let res = await fetch(`/api/dict/data/${configuredDictCode}`);
          if (res.ok) {
            let data = await res.json();
            if (data && data.length > 0) {
              const opts = data.map(d => ({ label: d.label || d.Label || d.value || d.Value, value: d.value || d.Value, key: d.key || d.Key || d.name || d.Name }));
              this.dictDataCache[propName] = opts;
              if (camel) this.dictDataCache[camel] = opts;
            }
          }
        } catch (e) {
          console.warn(`Load dictionary ${configuredDictCode} failed:`, e);
        }
      }
    },
    childPropName(child) {
      return child?.propertyName || child?.PropertyName || '';
    },
    childLabel(child) {
      return child?.label || child?.Label || this.childPropName(child) || '明细';
    },
    getIconClass,
    childCamelName(child) {
      const name = this.childPropName(child);
      if (!name) return '';
      return name.charAt(0).toLowerCase() + name.slice(1);
    },
    childEntityNameOf(child) {
      return child?.childEntityName || child?.ChildEntityName || '';
    },
    childViewKey(child) {
      return child?.viewCode || child?.ViewCode || this.childEntityNameOf(child);
    },
    ensureChildList(child) {
      const prop = this.childPropName(child);
      const camel = this.childCamelName(child);
      if (!prop) return [];
      let list = this.formData[camel];
      if (!Array.isArray(list) && Array.isArray(this.formData[prop])) list = this.formData[prop];
      if (!Array.isArray(list)) list = [];
      this.formData[camel] = list;
      this.formData[prop] = list;
      return list;
    },
    childRowsOf(child) {
      return this.ensureChildList(child);
    },
    childColumnsOf(child) {
      const prop = this.childPropName(child);
      const meta = this.childUiByProp[prop] || this.childUiByProp[this.childCamelName(child)];
      return (meta && meta.columns) || [];
    },
    childAllowsRowDrag(child) {
      const prop = this.childPropName(child);
      const meta = this.childUiByProp[prop] || this.childUiByProp[this.childCamelName(child)];
      return !!(meta && meta.allowRowDrag);
    },
    childMeta(child) {
      const prop = this.childPropName(child);
      return this.childUiByProp[prop] || this.childUiByProp[this.childCamelName(child)] || null;
    },
    childStageCommands(child) {
      return (this.childMeta(child)?.stageCommands) || [];
    },
    /** 弹窗排除：AttachChild（attached）永不进弹窗；BindChildProperty.HideInDialog 也不进弹窗。 */
    childExcludedFromDialog(child) {
      return child?.attached === true || child?.Attached === true
        || child?.hideInDialog === true || child?.HideInDialog === true;
    },
    dialogChildren() {
      return (this.uiConfig?.children || []).filter(child => !this.childExcludedFromDialog(child));
    },
    childAddRequiresSavedParent(child) {
      const prop = this.childPropName(child);
      if (!prop || !this.childUiByProp[prop]) return true;
      const cmds = this.childStageCommands(child);
      if (!cmds.length) return false;
      return cmds.every(cmd => getCommandModule(cmd.code || cmd.Code)?.stageNeedsParent);
    },
    childParentField(child) {
      return child?.parentField || child?.ParentField || ((this.uiConfig?.entityName || '') + 'Id');
    },
    currentRecordId() {
      return persistedRowId(this.formData);
    },
    /** 编辑模式：把子表已有行读进本地列表，之后的增删只改这份列表。 */
    async loadChildRows(child) {
      const parentId = this.currentRecordId();
      const entity = this.childEntityNameOf(child);
      const prop = this.childPropName(child);
      const filter = entityIdEq(this.childParentField(child), parentId);
      if (!filter || !entity || !prop) return;
      this.childLoading = { ...this.childLoading, [prop]: true };
      try {
        const rows = await loadEntityChildRows({child, parentId, parentEntity:this.uiConfig.entityName});
        const camel = this.childCamelName(child);
        this.formData[camel] = rows;
        this.formData[prop] = rows;
      } catch (err) {
        // 读不全就不能整表提交，否则缺的行会被当成删除。
        this.childLoadFailed = true;
        this.$toast?.error(`${child?.label || child?.Label || '明细'}加载失败：${err?.message || err}`);
      } finally {
        this.childLoading = { ...this.childLoading, [prop]: false };
      }
    },
    stagedKeysOf(child, keyField) {
      return this.ensureChildList(child)
        .map(row => pickField(row, keyField))
        .filter(v => v != null && String(v).trim() !== '')
        .map(v => String(v).trim());
    },
    /** 查找弹窗选中的目录行 → 本地子表新行（只抄子表有的列，键写进 keyField）。 */
    stageRowsInto(child, keyField, picks) {
      const list = this.ensureChildList(child);
      for (const { key, source } of picks || []) {
        list.push(this.buildChildRow(child, { source, keyField, keyValue: key }));
      }
      this.$toast?.success(`已加入 ${picks.length} 项，点「确定」后保存`);
    },
    /** 子表新行统一从这里出，键写两种大小写，和后端返回的行同一形状。 */
    buildChildRow(child, { source = null, keyField = '', keyValue, sortOrder } = {}) {
      const list = this.ensureChildList(child);
      const meta = this.childMeta(child);
      const order = sortOrder ?? (list.length + 1);
      return buildRow((meta && meta.columns) || [], {
        source,
        keyField,
        keyValue,
        extraFields: { sortOrder: order },
        aliases: (meta && meta.selectionAliases) || null
      });
    },
    async runStageCommand(child, cmd) {
      if (this.childLoading[this.childPropName(child)]) return;
      await runCustomCommand(cmd, {
        parentId: this.currentRecordId(),
        formData: this.formData,
        entityName: this.childEntityNameOf(child),
        viewCode: this.childViewKey(child),
        selectedRows: this.childSelection[this.childPropName(child)] || [],
        stagedKeys: (keyField) => this.stagedKeysOf(child, keyField),
        stageRows: (keyField, picks) => this.stageRowsInto(child, keyField, picks),
        $toast: this.$toast,
        $dialog: this.$dialog
      });
    },
    async loadChildUi() {
      const children = this.dialogChildren();
      this.childUiByProp = {};
      this.childSelection = {};
      this.childLoading = {};
      this.childLoadFailed = false;
      for (const child of children) {
        this.ensureChildList(child);
        const viewKey = this.childViewKey(child);
        const dataEntity = this.childEntityNameOf(child);
        const prop = this.childPropName(child);
        if (!viewKey || !prop) continue;
        try {
          const res = await fetch(`/api/meta/${viewKey}/ui`);
          const api = window.AclApi ? await window.AclApi.readApi(res) : { ok: res.ok, data: await res.json().catch(() => null) };
          const meta = api.data || api;
          const list = meta?.listProperties || meta?.ListProperties || [];
          const details = meta?.detailProperties || meta?.DetailProperties || [];
          const commands = meta?.commands || meta?.Commands || [];
          await preloadCommandModules(commands);
          const stageCommands = commands.filter(c => getCommandModule(c.code)?.supportsStaging);
          this.childUiByProp = {
            ...this.childUiByProp,
            [prop]: {
              columns: list.map(c => normalizeTableColumn(c)).filter(Boolean),
              selectionAliases: collectSelectionAliases(list, details),
              entityName: dataEntity || meta?.entityName || meta?.EntityName || viewKey,
              allowRowDrag: !!(meta.allowRowDrag ?? meta.AllowRowDrag),
              newRowPosition: meta.newRowPosition ?? meta.NewRowPosition ?? null,
              stageCommands
            }
          };
        } catch (err) {
          console.warn('[EntityFormModal] load child ui failed', viewKey, err);
        }
        if (!this.isNew) await this.loadChildRows(child);
      }
    },
    addChildRow(child) {
      const list = this.ensureChildList(child);
      // 未声明时插在第一行，序号取当前最小减一，保存后仍排在最前。
      const atEnd = newRowPositionOf(this.childMeta(child)) === 'last';
      const row = this.buildChildRow(child, {
        sortOrder: sortOrderForInsertedRow(list, atEnd ? 'last' : 'first')
      });
      if (atEnd) list.push(row);
      else list.unshift(row);
    },
    onChildSelection(child, e) {
      const prop = this.childPropName(child);
      this.childSelection = { ...this.childSelection, [prop]: (e && e.rows) || [] };
    },
    onChildRowDragEnd(child, payload) {
      const rows = payload && payload.rows;
      if (!Array.isArray(rows)) return;
      const list = this.ensureChildList(child);
      list.splice(0, list.length, ...rows);
      list.forEach((row, i) => {
        if (!row) return;
        row.sortOrder = i + 1;
        row.SortOrder = i + 1;
      });
    },
    removeChildRows(child) {
      const list = this.ensureChildList(child);
      const selected = this.childSelection[this.childPropName(child)] || [];
      if (!selected.length) {
        this.$toast?.warning(`请先勾选要删除的${child?.label || child?.Label || '行'}`);
        return;
      }
      const drop = new Set(selected);
      const next = list.filter(row => !drop.has(row));
      next.forEach((row, i) => {
        if (!row) return;
        row.sortOrder = i + 1;
        row.SortOrder = i + 1;
      });
      const prop = this.childPropName(child);
      const camel = this.childCamelName(child);
      this.formData[camel] = next;
      this.formData[prop] = next;
      this.childSelection = { ...this.childSelection, [prop]: [] };
    },
    attachChildLists(record) {
      for (const child of this.dialogChildren()) {
        const prop = this.childPropName(child);
        const camel = this.childCamelName(child);
        const list = this.ensureChildList(child);
        record[prop] = list;
        record[camel] = list;
      }
    },
    async saveForm() {
      if (this.isSaving || this.isInitializing || this.isView) return;
      this.isSaving = true;
      try { await this.submitForm(); }
      finally { this.isSaving = false; }
    },
    async submitForm() {
      if (!this.validateForm()) {
        this.$toast?.error(this.t('请先完善标红的必填项'));
        return;
      }

      const record = { ...this.formData };
      
      if (!this.isNew && this.initialData) {
          const persisted = persistedRowId(this.initialData);
          if (persisted) {
            record.id = persisted;
            record.Id = persisted;
          }
      }

      if (this.uiConfig && this.uiConfig.detailProperties) {
        for (const prop of this.uiConfig.detailProperties) {
          if (prop.editorType === 'Dropdown' || prop.editorType === 'Enum' || prop.EditorType === 'Dropdown' || prop.EditorType === 'Enum') {
            const propName = prop.propertyName || prop.PropertyName;
            const camel = propName ? (propName.charAt(0).toLowerCase() + propName.slice(1)) : '';
            const val = record[propName] ?? (camel ? record[camel] : null);
            if (val !== null && val !== undefined && val !== '') {
              const numVal = coerceIfSafeNumber(val);
              if (typeof numVal === 'number' && String(val).trim() !== '') {
                record[propName] = numVal;
                if (camel && camel !== propName) record[camel] = numVal;
              } else {
                // 若为英文枚举名（如 "Product"），且能匹配到 enumOptions 中的 key，则归一化为对应 int
                const opts = prop.enumOptions || prop.EnumOptions;
                if (opts && Array.isArray(opts)) {
                  const matched = opts.find(o => String(o.key || o.name || '').toLowerCase() === String(val).trim().toLowerCase());
                  if (matched && matched.value !== undefined) {
                    record[propName] = matched.value;
                    if (camel && camel !== propName) record[camel] = matched.value;
                  }
                }
              }
            } else {
              record[propName] = null;
              if (camel && camel !== propName) record[camel] = null;
            }
          }
          if (prop.editorType === 'Bool' || prop.editorType === 'Checkbox' || prop.editorType === 'Switch' ||
              prop.EditorType === 'Bool' || prop.EditorType === 'Checkbox' || prop.EditorType === 'Switch') {
            const propName = prop.propertyName || prop.PropertyName;
            const val = record[propName] ?? (propName ? record[propName.charAt(0).toLowerCase() + propName.slice(1)] : null);
            record[propName] = Boolean(val);
          }
        }
      }

      const hasChildren = this.dialogChildren().length > 0;
      if (hasChildren && this.childLoadFailed) {
        this.$toast?.error('明细没有加载完整，不能保存，请关闭后重新打开');
        return;
      }
      if (hasChildren) this.attachChildLists(record);
      record.__editedChildren = [...new Set([...this.dialogChildren().map(child => this.childPropName(child).toLowerCase()),
        ...(record._editedChildProperties || [])])];
      delete record._editedChildProperties;
      const payloadRecord = prepareEntityPayload(JSON.parse(JSON.stringify(record)));

      try {
        if (hasChildren) {
          const res = await fetch(`/api/data/${this.entityName}/save`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payloadRecord)
          });
          const api = window.AclApi ? await window.AclApi.readApi(res) : { ok: res.ok, data: await res.json().catch(() => null), message: res.statusText };
          if (!api.ok) {
            this.fieldErrors = api.errors || api.data || {};
            throw Object.assign(new Error(api.message || '保存失败'), { data: this.fieldErrors });
          }
        } else {
          const payload = {
            entity: this.entityName,
            inserts: this.isNew ? [payloadRecord] : [],
            updates: this.isNew ? [] : [payloadRecord],
            deletes: []
          };
          if (!window.HostUI?.executeCommand) throw new Error('HostUI Bridge 未初始化');
          await window.HostUI.executeCommand('EntityCrud', payload);
        }
        this.fieldErrors = {};
        this.$toast?.success('保存成功');
        this.savedSnapshot = JSON.stringify(this.formData);
        this.$emit('saved');
        this.$emit('update:visible', false);
      } catch (e) {
        this.fieldErrors = e.data || {};
        const entityLevel = this.fieldErrors[''] || [];
        if (Object.keys(this.fieldErrors).some(k => k !== '')) {
          this.$toast?.error(entityLevel.length > 0 ? entityLevel.join('\n') : '保存失败，请检查标红的字段');
        } else {
          this.$toast?.error('保存失败: ' + (entityLevel.join('\n') || e.message));
        }
      }
    }
  }
}
</script>

<style scoped>
.acl-form-dialog-panel {
  display: flex;
  flex-direction: column;
  height: 100%;
  max-height: 88vh;
  min-height: 0;
  background: var(--acl-color-bg-card, #ffffff);
  box-sizing: border-box;
  overflow: hidden;
}

.acl-form-dialog-header {
  height: 40px;
  padding: 0 var(--acl-gap-xl, 16px);
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--acl-gap-md, 8px);
  border-bottom: 1px solid var(--acl-color-border-light, #e2e8f0);
  background: var(--acl-color-bg-hover, #f8fafc);
  flex-shrink: 0;
}

.acl-form-dialog-title-wrap {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}

.acl-form-dialog-title {
  margin: 0;
  font-size: var(--acl-header-title-size, 13px);
  font-weight: 600;
  color: var(--acl-color-text-primary, #0f172a);
  white-space: nowrap;
}

.acl-form-dialog-close {
  min-width: 28px !important;
  height: 28px !important;
  padding: 0 !important;
  background: transparent !important;
  background-color: transparent !important;
  border: none !important;
  outline: none !important;
  box-shadow: none !important;
  border-radius: var(--acl-btn-border-radius, 4px);
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}

.acl-form-dialog-close:hover {
  background: var(--acl-color-border-light, #e2e8f0) !important;
  background-color: var(--acl-color-border-light, #e2e8f0) !important;
}

.acl-form-dialog-close:focus,
.acl-form-dialog-close:focus-visible {
  outline: none !important;
  border: none !important;
  box-shadow: none !important;
}

.acl-form-dialog-body {
  flex: 1 1 auto;
  overflow-y: auto;
  overflow-x: hidden;
  padding: 16px 20px;
  min-height: 0;
  box-sizing: border-box;
  background: var(--acl-color-bg-card, #ffffff);
}
.acl-form-dialog-body.is-scroll-suppressed {
  display: flex;
  flex-direction: column;
  overflow: hidden;
}

.acl-form-dialog-footer {
  flex-shrink: 0;
  padding: 10px 16px;
  border-top: 1px solid var(--acl-color-border-light, #e2e8f0);
  background: var(--acl-color-bg-hover, #f8fafc);
  box-sizing: border-box;
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: var(--acl-gap-md, 8px);
}

.acl-form-sub-tables {
  margin-top: var(--acl-form-group-margin, 10px);
  flex: none;
  display: flex;
  flex-direction: column;
  border: 1px solid var(--acl-color-border-light);
  border-radius: var(--acl-card-border-radius);
  background: var(--acl-color-bg-card);
  overflow: hidden;
}

.acl-form-sub-tabbar {
  display: flex;
  align-items: center;
  gap: 2px;
  height: 32px;
  padding: 0 var(--acl-gap-md, 8px);
  background: var(--acl-color-bg-hover);
  border-bottom: 1px solid var(--acl-color-border-light);
  flex-shrink: 0;
}

.acl-form-sub-tab {
  border: none;
  background: transparent;
  padding: 6px 14px;
  font-size: var(--acl-font-size-base, 12px);
  font-family: var(--acl-font-family);
  font-weight: 500;
  color: var(--acl-color-text-secondary);
  cursor: pointer;
  border-bottom: 1px solid transparent;
}

.acl-form-sub-tab:hover {
  color: var(--acl-color-primary);
}

.acl-form-sub-tab.is-active {
  color: var(--acl-color-primary);
  font-weight: 600;
  border-bottom-color: var(--acl-color-primary);
  background: var(--acl-color-bg-card);
}

.acl-form-local-child {
  display: flex;
  flex-direction: column;
  height: 280px;
  min-height: 0;
}

.acl-form-local-child > :deep(.acl-table-container) {
  flex: 1 1 0;
  min-height: 0;
}

.acl-form-sub-toolbar {
  display: flex;
  align-items: center;
  gap: var(--acl-form-col-gap, 12px);
  width: 100%;
  min-width: 0;
}

.acl-form-sub-title {
  margin: 0;
  font-size: var(--acl-header-title-size, 13px);
  font-weight: 600;
  color: var(--acl-color-text-primary);
  white-space: nowrap;
}

.acl-form-sub-actions {
  display: flex;
  align-items: center;
  gap: var(--acl-gap-xs, 4px);
}

.acl-form-local-child-hint {
  margin-left: auto;
  color: var(--acl-color-text-secondary);
  font-size: var(--acl-font-size-base, 12px);
}

.acl-form-sub-footer {
  flex-shrink: 0;
  display: flex;
  justify-content: flex-end;
  align-items: center;
  height: var(--acl-pager-height, 28px);
  padding: 0 var(--acl-gap-md, 8px);
  border-top: 1px solid var(--acl-color-border-light);
  background: var(--acl-color-bg-card);
  color: var(--acl-color-text-secondary);
  font-size: var(--acl-font-size-base, 12px);
}
</style>
