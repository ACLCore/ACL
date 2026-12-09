<template>
  <div class="acl-entity-form-body">
    <template v-for="(group, gIdx) in formGroups" :key="'group-' + (group.name || gIdx)">

      <!-- 1. GroupBox / FieldSet 风格 -->
      <fieldset
        v-if="group.name && (group.style === 'groupbox' || group.style === 'fieldset')"
        :class="['acl-form-fieldset', group.customClass]"
        :style="group.customStyle">
        <legend
          class="acl-form-legend"
          :class="{ 'acl-clickable': group.collapsible }"
          @click="group.collapsible && toggleGroup(group.name)">
          <span v-if="group.collapsible" class="acl-collapse-icon" :class="{ 'is-collapsed': isGroupCollapsed(group.name) }">
            <span class="vxe-icon-arrow-down"></span>
          </span>
          <span>{{ group.name }}</span>
          <span v-if="group.description" class="acl-group-desc">{{ group.description }}</span>
        </legend>
        <div
          v-show="!isGroupCollapsed(group.name)"
          class="acl-form-section-grid"
          :style="{ gridTemplateColumns: group.computedGridColumns }">
          <div
            v-for="prop in group.props"
            v-show="isPropVisible(prop)"
            :key="getPropName(prop)"
            :style="getItemStyle(prop, group.props)">
            <FormItemRenderer
              :key="getPropName(prop) + ':' + inputEpoch"
              :prop="prop"
              :model-value="getFieldValue(prop)"
              :form-data="formDataWithMeta"
              :dict-data-cache="dictDataCache"
              :entity-name="entityName"
              :load-selection-field="readSelectionField"
              :field-labels="fieldLabels"
              @update:model-value="setFieldValue(prop, $event)"
              @selection-change="edit => setFieldValue(prop, edit.value, edit.updates)" />
            <div v-for="msg in getFieldErrors(prop)" :key="msg" class="acl-field-error">{{ msg }}</div>
          </div>
        </div>
      </fieldset>

      <!-- 2. Card 风格 -->
      <div
        v-else-if="group.name && group.style === 'card'"
        :class="['acl-form-card', group.customClass]"
        :style="group.customStyle">
        <div
          class="acl-form-card-header"
          :class="{ 'acl-clickable': group.collapsible }"
          @click="group.collapsible && toggleGroup(group.name)">
          <div style="display: flex; align-items: center; gap: 6px;">
            <span v-if="group.collapsible" class="acl-collapse-icon" :class="{ 'is-collapsed': isGroupCollapsed(group.name) }">
              <span class="vxe-icon-arrow-down"></span>
            </span>
            <span class="acl-form-card-title">{{ group.name }}</span>
            <span v-if="group.description" class="acl-group-desc">{{ group.description }}</span>
          </div>
        </div>
        <div
          v-show="!isGroupCollapsed(group.name)"
          class="acl-form-card-body">
          <div
            class="acl-form-section-grid"
            :style="{ gridTemplateColumns: group.computedGridColumns }">
            <div
              v-for="prop in group.props"
              v-show="isPropVisible(prop)"
              :key="getPropName(prop)"
              :style="getItemStyle(prop, group.props)">
              <FormItemRenderer
              :key="getPropName(prop) + ':' + inputEpoch"
                :prop="prop"
                :model-value="getFieldValue(prop)"
                :form-data="formDataWithMeta"
                :dict-data-cache="dictDataCache"
                :entity-name="entityName"
              :load-selection-field="readSelectionField"
                :field-labels="fieldLabels"
                @update:model-value="setFieldValue(prop, $event)"
                @selection-change="edit => setFieldValue(prop, edit.value, edit.updates)" />
              <div v-for="msg in getFieldErrors(prop)" :key="msg" class="acl-field-error">{{ msg }}</div>
            </div>
          </div>
        </div>
      </div>

      <!-- 3. Divider 风格 -->
      <div
        v-else-if="group.name && group.style === 'divider'"
        :class="['acl-form-section', 'acl-form-section--divider', group.customClass]"
        :style="group.customStyle">
        <div
          class="acl-form-divider-header"
          :class="{ 'acl-clickable': group.collapsible }"
          @click="group.collapsible && toggleGroup(group.name)">
          <span v-if="group.collapsible" class="acl-collapse-icon" :class="{ 'is-collapsed': isGroupCollapsed(group.name) }">
            <span class="vxe-icon-arrow-down"></span>
          </span>
          <span class="acl-form-divider-title">{{ group.name }}</span>
          <span v-if="group.description" class="acl-group-desc">{{ group.description }}</span>
          <span class="acl-form-section-line"></span>
        </div>
        <div
          v-show="!isGroupCollapsed(group.name)"
          class="acl-form-section-grid"
          :style="{ gridTemplateColumns: group.computedGridColumns }">
          <div
            v-for="prop in group.props"
            v-show="isPropVisible(prop)"
            :key="getPropName(prop)"
            :style="getItemStyle(prop, group.props)">
            <FormItemRenderer
              :key="getPropName(prop) + ':' + inputEpoch"
              :prop="prop"
              :model-value="getFieldValue(prop)"
              :form-data="formDataWithMeta"
              :dict-data-cache="dictDataCache"
              :entity-name="entityName"
              :load-selection-field="readSelectionField"
              :field-labels="fieldLabels"
              @update:model-value="setFieldValue(prop, $event)"
              @selection-change="edit => setFieldValue(prop, edit.value, edit.updates)" />
            <div v-for="msg in getFieldErrors(prop)" :key="msg" class="acl-field-error">{{ msg }}</div>
          </div>
        </div>
      </div>

      <!-- 4. Plain 风格 -->
      <div
        v-else-if="group.name && group.style === 'plain'"
        :class="['acl-form-section', 'acl-form-section--plain', group.customClass]"
        :style="group.customStyle">
        <div
          class="acl-form-plain-header"
          :class="{ 'acl-clickable': group.collapsible }"
          @click="group.collapsible && toggleGroup(group.name)">
          <span v-if="group.collapsible" class="acl-collapse-icon" :class="{ 'is-collapsed': isGroupCollapsed(group.name) }">
            <span class="vxe-icon-arrow-down"></span>
          </span>
          <span class="acl-form-plain-title">{{ group.name }}</span>
          <span v-if="group.description" class="acl-group-desc">{{ group.description }}</span>
        </div>
        <div
          v-show="!isGroupCollapsed(group.name)"
          class="acl-form-section-grid"
          :style="{ gridTemplateColumns: group.computedGridColumns }">
          <div
            v-for="prop in group.props"
            v-show="isPropVisible(prop)"
            :key="getPropName(prop)"
            :style="getItemStyle(prop, group.props)">
            <FormItemRenderer
              :key="getPropName(prop) + ':' + inputEpoch"
              :prop="prop"
              :model-value="getFieldValue(prop)"
              :form-data="formDataWithMeta"
              :dict-data-cache="dictDataCache"
              :entity-name="entityName"
              :load-selection-field="readSelectionField"
              :field-labels="fieldLabels"
              @update:model-value="setFieldValue(prop, $event)"
              @selection-change="edit => setFieldValue(prop, edit.value, edit.updates)" />
            <div v-for="msg in getFieldErrors(prop)" :key="msg" class="acl-field-error">{{ msg }}</div>
          </div>
        </div>
      </div>

      <!-- 5. Line 导轨线风格（默认） -->
      <div
        v-else
        :class="['acl-form-section', 'acl-form-section--line', group.customClass]"
        :style="group.customStyle">
        <div
          v-if="group.name"
          class="acl-form-section-header"
          :class="{ 'acl-clickable': group.collapsible }"
          @click="group.collapsible && toggleGroup(group.name)">
          <span class="acl-form-section-indicator"></span>
          <span v-if="group.collapsible" class="acl-collapse-icon" :class="{ 'is-collapsed': isGroupCollapsed(group.name) }">
            <span class="vxe-icon-arrow-down"></span>
          </span>
          <span class="acl-form-section-title">{{ group.name }}</span>
          <span v-if="group.description" class="acl-group-desc">{{ group.description }}</span>
          <span class="acl-form-section-line"></span>
        </div>
        <div
          v-show="!isGroupCollapsed(group.name)"
          class="acl-form-section-grid"
          :style="{ gridTemplateColumns: group.computedGridColumns }">
          <div
            v-for="prop in group.props"
            v-show="isPropVisible(prop)"
            :key="getPropName(prop)"
            :style="getItemStyle(prop, group.props)">
            <FormItemRenderer
              :key="getPropName(prop) + ':' + inputEpoch"
              :prop="prop"
              :model-value="getFieldValue(prop)"
              :form-data="formDataWithMeta"
              :dict-data-cache="dictDataCache"
              :entity-name="entityName"
              :load-selection-field="readSelectionField"
              :field-labels="fieldLabels"
              @update:model-value="setFieldValue(prop, $event)"
              @selection-change="edit => setFieldValue(prop, edit.value, edit.updates)" />
            <div v-for="msg in getFieldErrors(prop)" :key="msg" class="acl-field-error">{{ msg }}</div>
          </div>
        </div>
      </div>

    </template>
  </div>
</template>

<script>
import { markSelectionCollectionEdited, clearDependentSelections, writeSelectionField } from '../helpers/selectionDependencies.js';
import { loadEntitySelectionRows } from './helpers/entityListData.js';
import FormItemRenderer from '/_content/ACLPlugins.Core/vue-components/FormItemRenderer.vue';

export default {
  name: 'EntityFormBody',
  components: { FormItemRenderer },
  emits: ['update:modelValue'],
  props: {
    modelValue: { type: Object, default: () => ({}) },
    uiConfig: { type: Object, required: true },
    entityName: { type: String, required: true },
    dictDataCache: { type: Object, default: () => ({}) },
    fieldErrors: { type: Object, default: () => ({}) },
    isNew: { type: Boolean, default: false },
    /** 弹窗等宿主自己处理 ConfirmOnChange 时接管写入，避免重复一套字段网格。 */
    onFieldInput: { type: Function, default: null }
  },
  data() {
    return {
      inputEpoch: 0,
      collapsedGroups: {}
    };
  },
  computed: {
    computedGridColumns() {
      const raw = this.uiConfig && (this.uiConfig.columnDefinitions || this.uiConfig.ColumnDefinitions);
      if (raw) return this.normalizeGridTemplate(raw);
      const cols = this.uiConfig.formColumns || this.uiConfig.FormColumns || 2;
      return `repeat(${cols}, 1fr)`;
    },
    computedFormProps() {
      let rawProps = this.uiConfig.detailProperties || this.uiConfig.DetailProperties;
      if (!rawProps || rawProps.length === 0) {
        rawProps = this.uiConfig.listProperties || this.uiConfig.ListProperties || this.uiConfig.properties || this.uiConfig.Properties || [];
      }
      const auditNames = new Set(['createdby', 'createdat', 'updatedby', 'updatedat', 'isdeleted', 'deletedat', 'deletedby']);
      return rawProps.filter(p => {
        const name = (p.propertyName || p.PropertyName || '').toLowerCase();
        return !auditNames.has(name);
      });
    },
    formGroups() {
      const props = this.computedFormProps;
      const groupMetaList = this.uiConfig.groups || this.uiConfig.Groups || [];
      const defaultRawStyle = this.uiConfig.defaultGroupStyle !== undefined
        ? this.uiConfig.defaultGroupStyle
        : (this.uiConfig.DefaultGroupStyle !== undefined ? this.uiConfig.DefaultGroupStyle : 'Line');

      const normalizeStyleName = (s) => {
        if (s == null) return 'line';
        if (typeof s === 'number') {
          return s === 1 ? 'groupbox' : s === 2 ? 'card' : s === 3 ? 'divider' : s === 4 ? 'plain' : 'line';
        }
        const str = String(s).trim().toLowerCase();
        if (str === 'fieldset') return 'groupbox';
        return str;
      };
      const defaultStyle = normalizeStyleName(defaultRawStyle);

      const hasAnyGroup = props.some(p => p.group || p.Group);
      if (!hasAnyGroup) {
        return [{
          name: null,
          style: defaultStyle,
          props,
          computedGridColumns: this.computedGridColumns,
          collapsible: false,
          description: '',
          customClass: '',
          customStyle: ''
        }];
      }

      const groups = [];
      let currentGroup = null;

      props.forEach(p => {
        const gName = p.group || p.Group || '';
        if (!currentGroup || currentGroup.name !== gName) {
          const matchedMeta = groupMetaList.find(g => (g.name || g.Name) === gName) || {};
          const propStyle = p.groupStyle || p.GroupStyle;
          const rawStyle = matchedMeta.style !== undefined
            ? matchedMeta.style
            : (matchedMeta.Style !== undefined ? matchedMeta.Style : (propStyle || defaultStyle));
          const style = normalizeStyleName(rawStyle);

          let groupGrid = null;
          const groupColDefs = matchedMeta.columnDefinitions || matchedMeta.ColumnDefinitions;
          const groupFormCols = matchedMeta.formColumns || matchedMeta.FormColumns;
          if (groupColDefs) {
            groupGrid = this.normalizeGridTemplate(groupColDefs);
          } else if (groupFormCols) {
            groupGrid = `repeat(${groupFormCols}, 1fr)`;
          }

          const collapsible = !!(matchedMeta.collapsible || matchedMeta.Collapsible);
          const defaultCollapsed = !!(matchedMeta.defaultCollapsed || matchedMeta.DefaultCollapsed);

          currentGroup = {
            name: gName,
            style, // 'groupbox', 'card', 'line', 'divider', 'plain'
            collapsible,
            defaultCollapsed,
            description: matchedMeta.description || matchedMeta.Description || '',
            customClass: matchedMeta.customClass || matchedMeta.CustomClass || '',
            customStyle: matchedMeta.customStyle || matchedMeta.CustomStyle || '',
            props: [],
            computedGridColumns: groupGrid || this.computedGridColumns
          };

          if (collapsible && this.collapsedGroups[gName] === undefined) {
            this.collapsedGroups[gName] = defaultCollapsed;
          }

          groups.push(currentGroup);
        }
        currentGroup.props.push(p);
      });
      return groups;
    },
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
        labels[name.charAt(0).toLowerCase() + name.slice(1)] = label;
      });
      return labels;
    },
    formDataWithMeta() {
      return { ...(this.modelValue || {}), isNew: this.isNew };
    },
    computedFields() {
      return this.uiConfig.computedFields || this.uiConfig.ComputedFields || [];
    }
  },
  watch: {
    modelValue: {
      deep: true,
      handler(val) {
        if (!window.AclUiRules || !val || this.onFieldInput) return;
        window.AclUiRules.applyComputedFields(this.computedFields, val, { isNew: this.isNew });
      }
    }
  },
  methods: {
    readSelectionField(request) {
      return loadEntitySelectionRows({...request, entity:this.entityName, viewCode:this.uiConfig.viewCode});
    },
    isGroupCollapsed(groupName) {
      if (!groupName) return false;
      return !!this.collapsedGroups[groupName];
    },
    toggleGroup(groupName) {
      if (!groupName) return;
      this.collapsedGroups[groupName] = !this.collapsedGroups[groupName];
    },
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
    getItemStyle(prop, groupProps) {
      if (!prop) return {};
      const style = {};
      let row = prop.row || prop.Row;
      if (row && groupProps && groupProps.length > 0) {
        const declaredRows = groupProps.map(p => p.row || p.Row).filter(r => r != null && r > 0);
        if (declaredRows.length > 0) {
          const minRow = Math.min(...declaredRows);
          if (minRow > 1) {
            row = row - minRow + 1;
          }
        }
      }
      const col = prop.column || prop.Column || prop.col || prop.Col;
      const colSpan = prop.colSpan || prop.ColSpan || ((prop.editorType === 'Memo' || prop.EditorType === 'Memo') ? 2 : 1);
      const rowSpan = prop.rowSpan || prop.RowSpan || 1;
      if (row) style.gridRow = `${row} / span ${rowSpan}`;
      else if (rowSpan > 1) style.gridRow = `span ${rowSpan}`;
      if (col) style.gridColumn = `${col} / span ${colSpan}`;
      else style.gridColumn = `span ${colSpan}`;
      return style;
    },
    getPropName(prop) {
      return prop ? (prop.propertyName || prop.PropertyName || '') : '';
    },
    isPropVisible(prop) {
      if (!window.AclUiRules) return true;
      return window.AclUiRules.isVisible(prop, this.formDataWithMeta, { isNew: this.isNew });
    },
    getFieldValue(prop) {
      const key = this.getPropName(prop);
      const data = this.modelValue || {};
      if (!key) return '';
      if (data[key] !== undefined) return data[key];
      const camel = key.charAt(0).toLowerCase() + key.slice(1);
      if (data[camel] !== undefined) return data[camel];
      const pascal = key.charAt(0).toUpperCase() + key.slice(1);
      return data[pascal] !== undefined ? data[pascal] : '';
    },
    async setFieldValue(prop, val, updates = {}) {
      if (typeof this.onFieldInput === 'function') {
        return this.onFieldInput(prop, val, updates);
      }
      const key = this.getPropName(prop);
      if (!key) return;
      const record = this.modelValue;
      const version = this._editVersion = (this._editVersion || 0) + 1;
      const oldValue = this.getFieldValue(prop);
      const changed = JSON.stringify(oldValue) !== JSON.stringify(val);
      const message = prop.confirmOnChange || prop.ConfirmOnChange;
      const hasOld = oldValue !== null && oldValue !== undefined && oldValue !== '';
      if (message && hasOld && changed) {
        const accepted = window.HostUI?.confirmAsync
          ? await window.HostUI.confirmAsync('确认修改', message) : window.confirm(message);
        if (record !== this.modelValue || version !== this._editVersion) return;
        if (!accepted) { this.inputEpoch++; return; }
      }
      const next = { ...(record || {}) };
      writeSelectionField(next, key, val);
      if (changed) clearDependentSelections(next, this.computedFormProps, key);
      for (const [field, value] of Object.entries(updates)) writeSelectionField(next, field, value);
      markSelectionCollectionEdited(next, prop);
      this.$emit('update:modelValue', next);
    },
    getFieldErrors(prop) {
      const key = this.getPropName(prop);
      if (!key) return [];
      const matched = Object.keys(this.fieldErrors || {}).find(k => k.toLowerCase() === key.toLowerCase());
      return matched ? this.fieldErrors[matched] : [];
    }
  }
};
</script>

<style scoped>
.acl-entity-form-body {
  width: 100%;
  box-sizing: border-box;
  padding: var(--acl-form-body-padding, 4px 6px);
}

/* 统一栅格容器间距 */
.acl-form-section-grid {
  display: grid;
  gap: var(--acl-form-row-gap, 8px) var(--acl-form-col-gap, 12px);
}

/* 基础段落 */
.acl-form-section {
  margin-bottom: var(--acl-form-group-margin, 10px);
}
.acl-form-section:last-child {
  margin-bottom: 0;
}

/* 交互手势与折叠小图标 */
.acl-clickable {
  cursor: pointer;
  user-select: none;
}
.acl-clickable:hover {
  opacity: 0.85;
}
.acl-collapse-icon {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  transition: transform 0.2s cubic-bezier(0.4, 0, 0.2, 1);
  font-size: 11px;
  margin-right: 4px;
}
.acl-collapse-icon.is-collapsed {
  transform: rotate(-90deg);
}
.acl-group-desc {
  font-size: var(--acl-font-size-sm, 11px);
  font-weight: normal;
  color: var(--acl-color-text-muted, #8a8886);
  margin-left: 8px;
}

/* 1. GroupBox / FieldSet */
.acl-form-fieldset {
  border: 1px solid var(--acl-color-border-light, #e2e8f0);
  border-radius: var(--acl-card-border-radius, 4px);
  padding: var(--acl-form-fieldset-padding, 4px 10px 8px 10px);
  margin: 0 0 var(--acl-form-group-margin, 10px) 0;
  box-sizing: border-box;
  background: var(--acl-color-bg-card, #ffffff);
}
.acl-form-fieldset:last-child {
  margin-bottom: 0;
}
.acl-form-legend {
  font-size: var(--acl-font-size-base, 12px);
  font-weight: 700;
  color: var(--acl-color-primary, #0078d4);
  padding: 0 6px;
  margin-left: 6px;
  width: auto;
  display: inline-flex;
  align-items: center;
}

/* 2. Card 风格 */
.acl-form-card {
  border: 1px solid var(--acl-color-border-light, #e2e8f0);
  border-radius: var(--acl-card-border-radius, 4px);
  background: var(--acl-color-bg-card, #ffffff);
  margin-bottom: var(--acl-form-group-margin, 10px);
  overflow: hidden;
  box-shadow: 0 1px 2px rgba(0, 0, 0, 0.03);
}
.acl-form-card:last-child {
  margin-bottom: 0;
}
.acl-form-card-header {
  background: var(--acl-color-bg-hover, #f8fafc);
  border-bottom: 1px solid var(--acl-color-border-light, #e2e8f0);
  padding: var(--acl-form-card-header-padding, 5px 10px);
  display: flex;
  align-items: center;
  justify-content: space-between;
}
.acl-form-card-title {
  font-size: var(--acl-font-size-base, 12px);
  font-weight: 700;
  color: var(--acl-color-text-primary, #323130);
}
.acl-form-card-body {
  padding: var(--acl-form-card-padding, 8px 10px);
}

/* 3. Divider 风格 */
.acl-form-divider-header {
  display: flex;
  align-items: center;
  gap: 6px;
  margin-bottom: 6px;
}
.acl-form-divider-title {
  font-size: var(--acl-font-size-base, 12px);
  font-weight: 600;
  color: var(--acl-color-text-primary, #323130);
  white-space: nowrap;
}

/* 4. Plain 风格 */
.acl-form-plain-header {
  display: flex;
  align-items: center;
  gap: 6px;
  margin-bottom: 6px;
}
.acl-form-plain-title {
  font-size: var(--acl-font-size-base, 12px);
  font-weight: 700;
  color: var(--acl-color-text-primary, #323130);
}

/* 5. Line 导轨线风格（当前默认） */
.acl-form-section-header {
  display: flex;
  align-items: center;
  gap: 6px;
  margin-bottom: 6px;
}
.acl-form-section-indicator {
  width: 3px;
  height: 12px;
  background-color: var(--acl-color-primary, #0078d4);
  border-radius: 2px;
}
.acl-form-section-title {
  font-size: var(--acl-font-size-base, 12px);
  font-weight: 700;
  color: var(--acl-color-primary, #0078d4);
  white-space: nowrap;
}
.acl-form-section-line {
  flex: 1;
  height: 1px;
  background-color: var(--acl-color-border-light, #e2e8f0);
  margin-left: 4px;
}

.acl-field-error {
  color: var(--acl-color-danger, #d03050);
  font-size: var(--acl-font-size-sm, 11px);
  margin-top: 2px;
}
</style>
