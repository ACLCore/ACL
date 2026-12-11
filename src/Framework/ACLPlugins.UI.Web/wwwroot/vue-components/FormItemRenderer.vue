<template>
  <div
    v-if="isVisible"
    class="acl-form-item"
    :class="fieldStyle.cssClass"
    :style="fieldStyleWrapperStyle"
    style="display: flex; flex-direction: column; gap: 4px;">
    <div class="acl-info-label-wrap">
      <label :id="controlId + '-label'" :for="controlId" class="acl-form-item-label" :class="{ 'is-required': isRequired }">
        {{ label }}
        <span v-if="isRequired" class="acl-form-item-required">*</span>
      </label>
      <span
        v-if="prop.info || prop.Info || prop.tooltip || prop.Tooltip"
        class="acl-info-trigger"
        tabindex="0"
        role="button"
        :aria-label="resolveInfoText()"
        @click.stop="onInfoClick($event)"
        @mouseenter="onInfoMouseEnter($event)"
        @mouseleave="onInfoMouseLeave()"
      >
        <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
      </span>
    </div>
    <span v-if="isBlockedByDependency" class="acl-field-dep-hint">{{ dependencyHint }}</span>
    <span v-for="msg in alertMessages" :key="msg" class="acl-field-alert">{{ msg }}</span>

    <!-- Readonly -->
    <div v-if="isReadonly && !prop.selection" class="acl-form-item-readonly" :style="{ maxWidth: controlMaxWidth }">
      {{ readonlyDisplay }}
    </div>

    <FormFieldEditor
      v-else
      :prop="prop"
      :model-value="modelValue"
      :form-data="formData"
      :load-selection-field="loadSelectionField"
      :selection-transport="selectionTransport"
      :selection="prop.selection"
      :disabled="prop.selection ? (isReadonly || isInteractionBlocked) : isInteractionBlocked"
      :control-id="controlId"
      :label="label"
      :required="isRequired"
      :max-width="controlMaxWidth"
      :editor-type="editorType"
      :memo-rows="memoRows"
      :bool-value="boolValue"
      :switch-state-text="switchStateText"
      :date-field-type="dateFieldType"
      :date-input-value="dateInputValue"
      :options="options"
      :dropdown-selected-value="dropdownSelectedValue"
      :is-multi-select="isMultiSelect"
      @update:model-value="$emit('update:modelValue', $event)"
      @selection-change="acceptSelection"
    />
  </div>
</template>

<script>
import { getBrowserDataSourceTransport } from './helpers/dataSourceTransport.js';
import FormFieldEditor from '/_content/ACLPlugins.Core/vue-components/FormFieldEditor.vue';
import { editorTypeOf, enumOptionsOf, isMultiSelectOf, labelOf, propertyNameOf } from '/_content/ACLPlugins.Core/vue-components/views/helpers/fieldMeta.js';
import { formatDateValue, toSiteInputValue } from '/_content/ACLPlugins.Core/vue-components/views/helpers/columnSchema.js';
import '/_content/ACLPlugins.Core/vue-components/helpers/infoPopover.js';

export default {
  name: 'FormItemRenderer',
  data() { return { controlId: 'acl-form-control-' + Math.random().toString(36).slice(2) }; },
  components: { FormFieldEditor },
  props: {
    loadSelectionField: { type: Function, default: null },
    prop: { type: Object, required: true },
    modelValue: { default: '' },
    formData: { type: Object, default: () => ({}) },
    dictDataCache: { type: Object, default: () => ({}) },
    entityName: { type: String, default: '' },
    // 各字段的中文标题，用于生成"请先选择供应商"这类提示
    fieldLabels: { type: Object, default: () => ({}) }
  },
  emits: ['update:modelValue', 'selection-change'],
  computed: {
    selectionTransport() { return this.prop.selection ? getBrowserDataSourceTransport() : null; },
    ruleContext() {
      return { isNew: !!(this.formData?.isNew || (!this.formData?.id && !this.formData?.Id)) };
    },
    label() {
      return labelOf(this.prop);
    },
    isVisible() {
      if (!window.AclUiRules) return true;
      return window.AclUiRules.isVisible(this.prop, this.formData, this.ruleContext);
    },
    isReadonly() {
      if (this.formData?.isView || this.formData?._isView) return true;
      if (window.AclUiRules) {
        return window.AclUiRules.isReadonly(this.prop, this.formData, this.ruleContext);
      }
      if (this.prop.isReadonly || this.prop.IsReadonly) return true;
      const isNew = this.ruleContext.isNew;
      if (isNew) {
        return !!(this.prop.isReadonlyOnInsert || this.prop.IsReadonlyOnInsert);
      }
      return !!(this.prop.isReadonlyOnUpdate || this.prop.IsReadonlyOnUpdate);
    },
    isRequired() {
      if (this.formData?.isView || this.formData?._isView) return false;
      if (!this.isVisible) return false;
      if (window.AclUiRules) {
        return window.AclUiRules.isRequired(this.prop, this.formData, this.ruleContext);
      }
      return !!(this.prop.isRequired || this.prop.IsRequired);
    },
    isDisabled() {
      if (!window.AclUiRules) return false;
      return window.AclUiRules.isDisabled(this.prop, this.formData, this.ruleContext);
    },
    isInteractionBlocked() {
      return this.isBlockedByDependency || this.isDisabled;
    },
    alertMessages() {
      if (!window.AclUiRules) return [];
      return window.AclUiRules.getAlerts(this.prop, this.formData, this.ruleContext);
    },
    fieldStyle() {
      if (!window.AclUiRules) return { cssClass: '', inlineStyle: {}, maxWidth: null };
      return window.AclUiRules.getFieldStyle(this.prop, this.formData, this.ruleContext);
    },
    fieldStyleWrapperStyle() {
      return this.fieldStyle.inlineStyle || {};
    },
    resolvedEditorMeta() {
      if (!window.AclUiRules) {
        return {
          editorType: editorTypeOf(this.prop, 'text')
        };
      }
      return window.AclUiRules.resolveEditorMeta(this.prop, this.formData, this.ruleContext);
    },
    editorType() {
      return editorTypeOf(this.resolvedEditorMeta, 'text');
    },
    memoRows() {
      const text = this.modelValue == null ? '' : String(this.modelValue);
      const lines = text.split(/\r?\n/).length;
      return Math.min(18, Math.max(4, lines + 1));
    },
    boolValue() {
      return this.modelValue === true || this.modelValue === 1;
    },
    switchStateText() {
      const translate = typeof this.t === 'function' ? this.t : (s => s);
      const name = propertyNameOf(this.prop).toLowerCase();
      const lbl = (this.label || '').toLowerCase();
      if (name.includes('enable') || lbl.includes('启用')) {
        return this.boolValue ? translate('已启用') : translate('已停用');
      }
      if (name.includes('valid') || lbl.includes('有效')) {
        return this.boolValue ? translate('有效') : translate('无效');
      }
      if (name.includes('visible') || lbl.includes('显示')) {
        return this.boolValue ? translate('显示') : translate('隐藏');
      }
      return this.boolValue ? translate('开启') : translate('关闭');
    },
    dateFieldType() {
      if (this.editorType === 'datetime') return 'datetime-local';
      if (this.editorType === 'time') return 'time';
      return 'date';
    },
    dateInputValue() {
      return toSiteInputValue(this.modelValue, this.editorType);
    },
    readonlyDisplay() {
      const translate = typeof this.t === 'function' ? this.t : (s => s);
      if (this.editorType === 'bool' || this.editorType === 'switch' || this.editorType === 'checkbox') return this.boolValue ? translate('是') : translate('否');
      if (this.editorType === 'password') return translate('已设置');
      if (this.editorType === 'date' || this.editorType === 'datetime' || this.editorType === 'time') {
        const type = this.editorType === 'datetime' ? 'DateTime' : (this.editorType === 'date' ? 'Date' : 'Time');
        const fmt = this.prop.format || this.prop.Format || '';
        const formatted = formatDateValue(this.modelValue, type, fmt);
        return formatted === null || formatted === undefined ? '' : String(formatted);
      }
      if (this.editorType === 'dropdown' || this.editorType === 'enum') {
        if (this.modelValue === null || this.modelValue === undefined || this.modelValue === '') return '';
        const valStr = String(this.modelValue).trim();
        const valLower = valStr.toLowerCase();
        const matched = this.options.find(o => {
          const oValStr = String(o.value !== undefined ? o.value : '').trim();
          const oKeyStr = String(o.key || o.name || '').trim().toLowerCase();
          const oLabelStr = String(o.label || '').trim().toLowerCase();
          return oValStr === valStr || oKeyStr === valLower || oLabelStr === valLower;
        });
        return matched ? matched.label : valStr;
      }
      return this.modelValue;
    },
    controlMaxWidth() {
      if (this.fieldStyle.maxWidth) return this.fieldStyle.maxWidth;
      if (this.prop.maxWidth || this.prop.MaxWidth) {
        return this.prop.maxWidth || this.prop.MaxWidth;
      }
      return '100%';
    },
    options() {
      const enumOpts = enumOptionsOf(this.prop);
      if (enumOpts && Array.isArray(enumOpts) && enumOpts.length > 0) {
        return enumOpts.map(o => ({
          label: o.label || o.Label || o.name || o.Name || o.key || o.Key || String(o.value ?? o.Value),
          value: o.value !== undefined ? o.value : o.Value,
          key: o.key || o.Key || o.name || o.Name
        }));
      }
      const propName = propertyNameOf(this.prop);
      const camel = propName ? (propName.charAt(0).toLowerCase() + propName.slice(1)) : '';
      return (this.dictDataCache && (this.dictDataCache[propName] || (camel && this.dictDataCache[camel]))) || [];
    },
    isMultiSelect() {
      return isMultiSelectOf(this.prop);
    },
    dropdownSelectedValue() {
      if (this.modelValue === null || this.modelValue === undefined || this.modelValue === '') {
        return '';
      }
      const valStr = String(this.modelValue).trim();
      const valLower = valStr.toLowerCase();
      const matched = this.options.find(o => {
        const oValStr = String(o.value !== undefined ? o.value : '').trim();
        const oKeyStr = String(o.key || o.name || '').trim().toLowerCase();
        const oLabelStr = String(o.label || '').trim().toLowerCase();
        return oValStr === valStr || oKeyStr === valLower || oLabelStr === valLower;
      });
      if (matched && matched.value !== undefined) {
        return String(matched.value);
      }
      return valStr;
    },
    dependsOn() {
      const deps = this.prop.dependsOn || this.prop.DependsOn;
      return Array.isArray(deps) ? deps : [];
    },
    // 上游字段没值时本字段不可选：避免下游拿全表数据
    missingDependencies() {
      return this.dependsOn.filter(dep => !this.hasFormValue(dep));
    },
    isBlockedByDependency() {
      return this.missingDependencies.length > 0;
    },
    dependencyHint() {
      if (!this.isBlockedByDependency) return '';
      const names = this.missingDependencies.map(dep => this.resolveFieldLabel(dep));
      return typeof this.t === 'function' ? this.t('请先选择{0}', names.join('、')) : `请先选择${names.join('、')}`;
    }
  },
  methods: {
    acceptSelection(edit) {
      if (this.isReadonly || this.isInteractionBlocked) return;
      this.$emit('selection-change', edit);
    },
    resolveInfoText() {
      return this.prop.info || this.prop.Info || this.prop.tooltip || this.prop.Tooltip || '';
    },
    resolveInfoPlacement() {
      return this.prop.infoPlacement || this.prop.InfoPlacement || 'top';
    },
    onInfoClick(e) {
      e?.stopPropagation();
      const text = this.resolveInfoText();
      if (!text) return;
      window.AclInfoPopover?.toggle(e.currentTarget, text, this.resolveInfoPlacement());
    },
    onInfoMouseEnter(e) {
      const text = this.resolveInfoText();
      if (!text) return;
      window.AclInfoPopover?.onMouseEnter(e.currentTarget, text, this.resolveInfoPlacement());
    },
    onInfoMouseLeave() {
      window.AclInfoPopover?.onMouseLeave();
    },
    isForeignKeyField(field) {
      return /Ids?$/i.test(String(field || ''));
    },
    hasFormValue(field) {
      if (!field || !this.formData) return false;
      const camel = field.charAt(0).toLowerCase() + field.slice(1);
      const pascal = field.charAt(0).toUpperCase() + field.slice(1);
      const val = this.formData[field] ?? this.formData[camel] ?? this.formData[pascal];
      if (val === null || val === undefined || val === '') return false;
      // 外键未选时后端会落成 0；枚举 0（如形态=成品）仍是有效值
      if (String(val) === '0' && this.isForeignKeyField(field)) return false;
      return true;
    },
    resolveFieldLabel(dep) {
      const labels = this.fieldLabels || {};
      if (labels[dep]) return labels[dep];
      const key = Object.keys(labels).find(k => k.toLowerCase() === String(dep).toLowerCase());
      return key ? labels[key] : dep;
    }
  }
}
</script>

<style scoped>
.acl-form-item-label {
  font-size: var(--acl-font-size-base, 12px);
  font-weight: var(--acl-font-weight-normal, 400);
  color: var(--acl-color-text-primary);
}
.acl-form-item-label.is-required {
  font-weight: var(--acl-font-weight-medium, 500);
}

.acl-form-item-readonly {
  display: flex;
  align-items: center;
  padding: 0 var(--acl-control-padding-x, 6px);
  background: var(--acl-color-bg-page);
  border: 1px solid var(--acl-color-border-light, #e2e8f0);
  border-radius: var(--acl-control-border-radius, 3px);
  height: var(--acl-control-height, 26px);
  min-height: var(--acl-control-height, 26px);
  box-sizing: border-box;
  font-size: var(--acl-control-font-size, 12px);
  color: var(--acl-color-text-secondary, #555);
  width: 100%;
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
}

.acl-field-dep-hint {
  font-size: var(--acl-font-size-sm, 11px);
  color: var(--acl-color-warning-text, var(--acl-color-text-muted));
}

.acl-form-item-required {
  color: var(--acl-color-danger-text, #c62828);
  margin-left: 2px;
}

.acl-field-alert {
  font-size: var(--acl-font-size-sm, 11px);
  color: var(--acl-color-warning-text, #b26a00);
}

/* ── InfoLabel ─ ⓘ 辅助提示 ── */
.acl-info-label-wrap {
  display: inline-flex;
  align-items: center;
  gap: 4px;
}
.acl-info-trigger {
  display: inline-flex;
  align-items: center;
  cursor: help;
  color: var(--acl-color-text-secondary, #605e5c);
  transition: color 0.15s;
  line-height: 1;
  outline: none;
}
.acl-info-trigger:hover,
.acl-info-trigger:focus-visible {
  color: var(--acl-color-primary, #0078d4);
}
.acl-info-icon {
  font-size: 13px;
}
</style>
