<template>
  <div class="acl-checkbox-cell-wrapper" :class="{ 'is-indeterminate': indeterminate }" @click.stop @mousedown.stop @pointerdown.stop>
    <fluent-checkbox
      :checked="checked"
      :disabled.attr="disabled ? '' : null"
      :indeterminate="indeterminate"
      :aria-label="ariaLabel"
      @change.stop="!disabled && $emit('change', !!$event.target.checked)"
    >
      <span v-if="indeterminate" slot="indeterminate-indicator" class="acl-checkbox-indeterminate"></span>
    </fluent-checkbox>
  </div>
</template>

<script>
export default {
  name: 'AclFluentCheckbox',
  props: {
    checked: { type: Boolean, default: false },
    disabled: { type: Boolean, default: false },
    indeterminate: { type: Boolean, default: false },
    ariaLabel: { type: String, default: '选择行' }
  },
  emits: ['change']
};
</script>

<style scoped>
.acl-checkbox-cell-wrapper {
  display: flex !important;
  align-items: center !important;
  justify-content: center !important;
  width: 100% !important;
  height: 100% !important;
  min-height: inherit !important;
  margin: 0 !important;
  padding: 0 !important;
  line-height: 1 !important;
}

.acl-checkbox-cell-wrapper.is-indeterminate fluent-checkbox {
  background: var(--colorCompoundBrandBackground, var(--acl-color-primary));
  border-color: var(--colorCompoundBrandBackground, var(--acl-color-primary));
}

.acl-checkbox-indeterminate {
  position: absolute;
  width: 8px;
  height: 2px;
  inset: 0;
  margin: auto;
  background: var(--colorNeutralForegroundOnBrand, var(--acl-color-text-inverse));
  border-radius: 1px;
  pointer-events: none;
}

</style>
