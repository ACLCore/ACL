<template>
  <!-- Switch Editor -->
  <div
    v-if="editorType === 'switch' || editorType === 'bool'"
    class="acl-switch-wrapper"
    :class="{ 'is-disabled': disabled }"
    :style="{ maxWidth }">
    <fluent-switch
      :id="controlId"
      :aria-label="label"
      :checked="boolValue"
      :disabled.attr="disabled ? '' : null"
      @change="!disabled && $emit('update:modelValue', !!$event.target.checked)">
      {{ switchStateText }}
    </fluent-switch>
  </div>

  <!-- Checkbox Editor -->
  <fluent-checkbox
    v-else-if="editorType === 'checkbox'"
    class="acl-form-editor-checkbox"
    :id="controlId"
    :aria-labelledby="controlId + '-label'"
    :aria-label="label"
    :aria-required="required"
    :checked="boolValue"
    :disabled="disabled"
    @change="$emit('update:modelValue', !!$event.target.checked)"
    :style="{ maxWidth }"
  ></fluent-checkbox>

  <!-- Password Editor -->
  <fluent-text-input
    v-else-if="editorType === 'password'"
    :id="controlId"
    :aria-labelledby="controlId + '-label'"
    :aria-label="label"
    :aria-required="required"
    type="password"
    :value="modelValue"
    :disabled="disabled"
    @input="$emit('update:modelValue', $event.target.value)"
    autocomplete="new-password"
    :style="{ width: '100%', maxWidth }"
  ></fluent-text-input>

  <!-- Date / DateTime / Time -->
  <fluent-text-input
    v-else-if="editorType === 'date' || editorType === 'datetime' || editorType === 'time'"
    :id="controlId"
    :aria-labelledby="controlId + '-label'"
    :aria-label="label"
    :aria-required="required"
    :type="dateFieldType"
    :value="dateInputValue"
    :disabled="disabled"
    @input="$emit('update:modelValue', onDateInput($event.target.value))"
    autocomplete="off"
    :style="{ width: '100%', maxWidth }"
  ></fluent-text-input>

  <!-- Memo Editor -->
  <fluent-textarea
    v-else-if="editorType === 'memo'"
    :id="controlId"
    :aria-labelledby="controlId + '-label'"
    :aria-label="label"
    :aria-required="required"
    :value="modelValue"
    :disabled="disabled"
    resize="vertical"
    @input="$emit('update:modelValue', $event.target.value)"
    autocomplete="off"
    :style="{ width: '100%', '--min-block-size': Math.max(80, memoRows * 18 + 12) + 'px' }"
  ></fluent-textarea>

  <!-- Image URL + preview -->
  <div
    v-else-if="editorType === 'image'"
    style="display: flex; flex-direction: column; gap: 8px; width: 100%;"
    :style="{ maxWidth }">
    <fluent-text-input
      :id="controlId"
      :aria-labelledby="controlId + '-label'"
      :aria-label="label"
      :aria-required="required"
      :value="modelValue"
      :disabled="disabled"
      :placeholder="t('图片 URL')"
      @input="$emit('update:modelValue', $event.target.value)"
      autocomplete="off"
      style="width: 100%;"
    ></fluent-text-input>
    <img
      v-if="modelValue"
      :src="modelValue"
      :alt="t('预览')"
      style="max-width: 120px; max-height: 72px; object-fit: contain; border: 1px solid var(--acl-color-border-light); border-radius: var(--acl-control-border-radius); background: var(--acl-color-bg-card);"
      @error="$event.target.style.display='none'"
    />
  </div>

  <!-- Selection Editor -->
  <AclSelectionInput
    v-else-if="selection"
    :selection="selection"
    :model-value="modelValue"
    :host-row="formData"
    :transport="selectionTransport"
    :load-selection-field="loadSelectionField"
    :disabled="disabled"
    @selection-change="$emit('selection-change', $event)"
  />

  <!-- Single Select Dropdown / Enum Editor -->
  <fluent-dropdown
    v-else-if="(editorType === 'enum' || editorType === 'dropdown') && !isMultiSelect"
    :id="controlId"
    :aria-labelledby="controlId + '-label'"
    :aria-label="label"
    :aria-required="required"
    :disabled="disabled"
    @change="onDropdownChange"
    :style="{ width: '100%', maxWidth }">
    <fluent-listbox>
      <fluent-option value="" :selected="dropdownSelectedValue === ''">{{ t('-- 请选择 --') }}</fluent-option>
      <fluent-option
        v-for="opt in options"
        :key="opt.value"
        :value="String(opt.value)"
        :selected="String(opt.value) === dropdownSelectedValue">
        {{ opt.label }}
      </fluent-option>
    </fluent-listbox>
  </fluent-dropdown>

  <!-- MultiSelect Editor -->
  <AclMultiSelect
    v-else-if="editorType === 'multiselect' || isMultiSelect"
    :model-value="modelValue"
    :options="options"
    :multiple="true"
    :disabled="disabled"
    @update:model-value="$emit('update:modelValue', $event)"
    :style="{ width: '100%', maxWidth }"
  />

  <!-- Number Editor -->
  <fluent-text-input
    v-else-if="editorType === 'number' || editorType === 'amount'"
    :id="controlId"
    :aria-labelledby="controlId + '-label'"
    :aria-label="label"
    :aria-required="required"
    type="number"
    :value="modelValue"
    :min="prop.min ?? prop.Min"
    :max="prop.max ?? prop.Max"
    :disabled="disabled"
    @input="$emit('update:modelValue', $event.target.value === '' ? null : Number($event.target.value))"
    :autocomplete="prop.autoComplete || prop.AutoComplete || 'off'"
    :style="{ width: '100%', maxWidth }"
  ></fluent-text-input>

  <!-- Default Text Editor -->
  <fluent-text-input
    v-else
    :id="controlId"
    :aria-labelledby="controlId + '-label'"
    :aria-label="label"
    :aria-required="required"
    :value="modelValue"
    :disabled="disabled"
    @input="$emit('update:modelValue', $event.target.value)"
    :autocomplete="prop.autoComplete || prop.AutoComplete || 'off'"
    :style="{ width: '100%', maxWidth }"
  ></fluent-text-input>
</template>

<script>
import AclSelectionInput from './AclSelectionInput.vue';
import AclMultiSelect from '/_content/ACLPlugins.Core/vue-components/AclMultiSelect.vue';
import { fromSiteInputValue } from '/_content/ACLPlugins.Core/vue-components/views/helpers/columnSchema.js';

export default {
  name: 'FormFieldEditor',
  components: { AclSelectionInput, AclMultiSelect },
  props: {
    prop: { type: Object, required: true },
    modelValue: { default: '' },
    formData: { type: Object, default: () => ({}) },
    loadSelectionField: { type: Function, default: null },
    selectionTransport: { type: Object, default: null },
    selection: { type: Object, default: null },
    disabled: { type: Boolean, default: false },
    controlId: { type: String, required: true },
    label: { type: String, default: '' },
    required: { type: Boolean, default: false },
    maxWidth: { type: String, default: '100%' },
    editorType: { type: String, default: 'text' },
    memoRows: { type: Number, default: 4 },
    boolValue: { type: Boolean, default: false },
    switchStateText: { type: String, default: '' },
    dateFieldType: { type: String, default: 'date' },
    dateInputValue: { type: String, default: '' },
    options: { type: Array, default: () => [] },
    dropdownSelectedValue: { type: String, default: '' },
    isMultiSelect: { type: Boolean, default: false }
  },
  emits: ['update:modelValue', 'selection-change'],
  methods: {
    onDateInput(val) {
      return fromSiteInputValue(val, this.editorType);
    },
    onDropdownChange(e) {
      const val = e.target.value;
      if (val === '' || val === null || val === undefined) {
        this.$emit('update:modelValue', null);
        return;
      }
      const matched = this.options.find(o => String(o.value) === String(val));
      this.$emit('update:modelValue', matched && matched.value !== undefined ? matched.value : val);
    }
  }
}
</script>

<style scoped>
.acl-form-editor-checkbox {
  margin-block: calc((var(--acl-control-height, 26px) - var(--acl-checkbox-size, 16px)) / 2);
}
</style>
