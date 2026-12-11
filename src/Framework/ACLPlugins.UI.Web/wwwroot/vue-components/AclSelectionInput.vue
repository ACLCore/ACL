<template>
  <div ref="anchorRef" class="acl-selection-input-wrapper" style="position:relative;display:flex;align-items:center;width:100%;height:100%;box-sizing:border-box">
    <AclSelectionField :text="displayText" :disabled="effectiveDisabled" :disabled-hint="effectiveDisabledHint"
      :placeholder="placeholder || (keys.length ? '' : t('请选择...'))" :clearable="keys.length > 0 || !!displayText"
      :icon="triggerIconName" :open-label="openActionLabel" :error="error" @open="open" @clear="clear" />
    <component
      :is="selectionComponent"
      v-model:visible="visible"
      :anchor-el="() => $refs.anchorRef"
      :transport="transport"
      :source-key="selection.sourceKey"
      :initial-keys="keys"
      :parameters="parameters"
      :multiple="selection.multiple"
      :must-be-leaf="selection.mustBeLeaf"
      :authorization-context="authorizationContext"
      @confirm="accept"
    />
  </div>
</template>

<script>
import AclSelectionField from './AclSelectionField.vue';
import AclModalPicker from './AclModalPicker.vue';
import AclRemoteSelect from './AclRemoteSelect.vue';
import AclCascader from './AclCascader.vue';
import { parseSelectionValue } from './helpers/selectionValue.js';
import { selectionFieldValue } from './helpers/selectionDependencies.js';
import { collectionSelectionKeys, isSelectionCollectionComplete, selectionParameters, selectionEdit } from './helpers/fieldDataBinding.js';

export default {
  name: 'AclSelectionInput',
  components: { AclSelectionField, AclModalPicker, AclRemoteSelect, AclCascader },
  props: {
    modelValue: { default: null },
    selection: { type: Object, required: true },
    hostRow: { type: Object, default: () => ({}) },
    transport: { type: Object, required: true },
    loadSelectionField: { type: Function, default: null },
    disabled: Boolean,
    disabledHint: { type: String, default: '' },
    placeholder: { type: String, default: '' },
    authorizationContext: { type: String, default: null }
  },
  emits: ['selection-change'],
  data: () => ({
    visible: false,
    labels: [],
    error: '',
    loading: false,
    snapshotRows: null,
    snapshotContext: null
  }),
  computed: {
    selectionComponent() {
      if (this.selection.presentation === 'Cascader') return 'AclCascader';
      if (this.selection.presentation === 'Dropdown') return 'AclRemoteSelect';
      return 'AclModalPicker';
    },
    keys() {
      if (this.selection.storage === 'collection') {
        const rows = this.snapshotContext === this.contextSignature ? this.snapshotRows
          : isSelectionCollectionComplete(this.hostRow, this.selection) ? (this.modelValue || []) : [];
        return collectionSelectionKeys(rows || [], this.selection);
      }
      return parseSelectionValue(this.modelValue, this.selection.storage || 'scalar', this.selection.separator || ',');
    },
    parameterState() {
      return selectionParameters(this.selection, this.hostRow);
    },
    parameters() {
      return this.parameterState.parameters;
    },
    missing() {
      return this.parameterState.missing;
    },
    effectiveDisabled() {
      return this.disabled || this.loading || (this.missing && this.missing.length > 0);
    },
    effectiveDisabledHint() {
      if (this.loading) return this.t('正在加载已选内容…');
      if (this.disabledHint) return this.disabledHint;
      if (this.missing && this.missing.length > 0) return this.t('请先填写上游字段: {0}', this.missing.join(', '));
      return '';
    },
    isDropdownPresentation() {
      return this.selection.presentation === 'Dropdown' || this.selection.presentation === 'Cascader';
    },
    openActionLabel() {
      return this.isDropdownPresentation ? this.t('展开下拉选项') : this.t('打开选择窗口');
    },
    triggerIconName() {
      if (this.selection.icon) {
        return this.selection.icon.includes(':') ? this.selection.icon : `fluent:${this.selection.icon}`;
      }
      if (this.isDropdownPresentation) {
        return this.visible ? 'fluent:chevron-up-16-regular' : 'fluent:chevron-down-16-regular';
      }
      return this.selection.multiple
        ? 'fluent:window-bullet-list-20-regular'
        : 'fluent:window-ad-20-regular';
    },
    contextSignature() {
      return JSON.stringify([this.selection.sourceKey, this.parameters, this.authorizationContext,
        selectionFieldValue(this.hostRow, 'id')]);
    },
    signature() {
      return JSON.stringify([this.selection.sourceKey, this.parameters, this.keys, this.authorizationContext]);
    },
    displayText() {
      if (this.selection.displayField && !isSelectionCollectionComplete(this.hostRow, this.selection))
        return String(selectionFieldValue(this.hostRow, this.selection.displayField) || '');
      return this.labels.length ? this.labels.join('、') : this.keys.join('、');
    }
  },
  watch: {
    authorizationContext() {
      this.invalidate();
    },
    contextSignature() { this.invalidate(); },
    modelValue: { deep:true, handler() { this.invalidate(); } },
    signature: {
      immediate: true,
      handler() {
        this.resolveLabels();
      }
    },
    disabled(value) {
      if (value) this.invalidate();
    }
  },
  mounted() {
    this._sessionChanged = () => {
      this.invalidate();
      this.resolveLabels();
    };
    window.addEventListener('acl:session-changed', this._sessionChanged);
  },
  beforeUnmount() {
    window.removeEventListener('acl:session-changed', this._sessionChanged);
    this._labelVersion = (this._labelVersion || 0) + 1;
    this._labelAbort?.abort();
    this.invalidate();
  },
  methods: {
    invalidate() {
      this.visible = false;
      this._readVersion = (this._readVersion || 0) + 1;
      this._readAbort?.abort();
      this.loading = false;
      this.snapshotRows = null;
      this.snapshotContext = null;
    },
    async prepare() {
      if (this.effectiveDisabled) return false;
      if (this.selection.storage !== 'collection') return true;
      if (isSelectionCollectionComplete(this.hostRow, this.selection)) {
        this.snapshotRows = this.modelValue || [];
        this.snapshotContext = this.contextSignature;
        return true;
      }
      if (this.snapshotContext === this.contextSignature && this.snapshotRows) return true;
      const version = this._readVersion = (this._readVersion || 0) + 1;
      const context = this.contextSignature;
      this._readAbort?.abort();
      this._readAbort = new AbortController();
      this.loading = true;
      this.error = '';
      try {
        if (!this.loadSelectionField) throw new Error(this.t('页面未提供集合字段读取方法'));
        const rows = await this.loadSelectionField({ row: this.hostRow, field: this.selection.targetField,
          signal: this._readAbort.signal });
        if (version !== this._readVersion || context !== this.contextSignature || this.disabled) return false;
        collectionSelectionKeys(rows, this.selection);
        this.snapshotRows = rows;
        this.snapshotContext = context;
        return true;
      } catch (error) {
        if (version === this._readVersion && error.name !== 'AbortError') this.error = error.message;
        return false;
      } finally {
        if (version === this._readVersion) this.loading = false;
      }
    },
    async clear() {
      if (!await this.prepare()) return;
      this.visible = false;
      this.accept({ keys: [], items: [], unavailableKeys: [] });
    },
    async open() {
      if (this.visible) {
        this.visible = false;
        return;
      }
      if (await this.prepare()) this.visible = true;
    },
    async resolveLabels() {
      const version = this._labelVersion = (this._labelVersion || 0) + 1;
      this._labelAbort?.abort();
      this._labelAbort = new AbortController();
      this.labels = [];
      this.error = '';
      if (!this.keys.length || this.missing.length) return;
      try {
        const result = await this.transport.resolve(
          { sourceKey: this.selection.sourceKey, parameters: this.parameters, authorizationContext: this.authorizationContext },
          this.keys,
          { signal: this._labelAbort.signal }
        );
        if (version !== this._labelVersion) return;
        const rows = new Map(result.items.map(item => [item.key, item]));
        this.labels = this.keys.map(key => rows.get(key)?.label || key);
      } catch (error) {
        if (version === this._labelVersion && error.name !== 'AbortError') {
          this.error = error.message;
        }
      }
    },
    accept(result) {
      if (this.effectiveDisabled) return;
      try {
        if (this.selection.storage === 'collection' && this.snapshotContext !== this.contextSignature)
          throw new Error(this.t('集合未完整加载，请重新打开选择'));
        if (this.selection.storage === 'collection' && JSON.stringify(this.keys) === JSON.stringify(result.keys)) return;
        this.$emit('selection-change', selectionEdit(this.selection, result, this.snapshotRows || []));
      } catch (error) {
        this.error = error.message;
      }
    }
  }
};
</script>
