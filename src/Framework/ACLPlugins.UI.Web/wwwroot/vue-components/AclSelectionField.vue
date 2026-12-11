<template>
  <div class="acl-selection-field" :class="{'is-disabled':disabled,'is-focused':focused,'is-hovered':hovered}"
    @mouseenter="hovered=true" @mouseleave="hovered=false" @click="open">
    <fluent-text-input class="acl-lookup-fluent-field" :value="text" readonly :disabled="disabled"
      :placeholder="disabled ? (disabledHint || t('请先选择上游字段')) : (placeholder || t('请选择...'))"
      :title="disabled ? disabledHint : text" :style="{cursor:disabled?'not-allowed':'pointer'}"
      @focus="focused=true" @blur="blur" @keyup.enter.stop="open" @click.stop="open">
      <fluent-button v-if="clearable && !disabled && (focused || hovered)" slot="end" appearance="transparent"
        class="acl-lookup-fluent-btn acl-clear-btn" :title="t('清空')" :aria-label="t('清空选择')" tabindex="-1"
        @mousedown.prevent.stop @click.prevent.stop="$emit('clear')">
        <iconify-icon icon="fluent:dismiss-circle-16-regular" class="acl-clear-icon"></iconify-icon>
      </fluent-button>
      <fluent-button slot="end" appearance="transparent" class="acl-lookup-fluent-btn" :disabled="disabled"
        :title="disabled ? disabledHint : (openLabel || t('打开选择窗口'))" :aria-label="openLabel || t('打开选择窗口')" tabindex="-1"
        @mousedown.prevent.stop @click.prevent.stop="open">
        <iconify-icon :icon="icon" :class="['acl-lookup-icon', { 'is-compact': icon && icon.includes('-16-') }]"></iconify-icon>
      </fluent-button>
    </fluent-text-input>
    <span v-if="error" role="alert" class="acl-selection-error">{{ error }}</span>
  </div>
</template>
<script>
// Shared appearance only. The owner controls loading, selection and draft changes.
export default {
  name:'AclSelectionField',emits:['open','clear'],
  props:{text:{type:String,default:''},disabled:Boolean,disabledHint:{type:String,default:''},
    placeholder:{type:String,default:''},clearable:Boolean,error:String,
    icon:{type:String,default:'fluent:window-ad-20-regular'},openLabel:{type:String,default:''}},
  data:()=>({focused:false,hovered:false}),
  beforeUnmount(){clearTimeout(this._blurTimer);},
  methods:{
    open(){if(!this.disabled)this.$emit('open');},
    blur(){clearTimeout(this._blurTimer);this._blurTimer=setTimeout(()=>this.focused=false,150);}
  }
};
</script>
<style scoped>
.acl-selection-field {
  position: relative;
  width: 100%;
  display: flex;
  align-items: center;
}

.acl-lookup-fluent-field {
  width: 100%;
}

.acl-lookup-fluent-field::part(control) {
  cursor: inherit;
}

.acl-lookup-fluent-btn {
  height: calc(var(--acl-control-height, 26px) - 2px) !important;
  min-height: 0;
  min-width: 22px !important;
  padding: 0 2px !important;
  margin: 0 !important;
  border-radius: 0;
  background: transparent !important;
  border: none !important;
  box-shadow: none !important;
  display: flex !important;
  align-items: center !important;
  justify-content: center !important;
}

.acl-lookup-fluent-btn:hover {
  background: transparent !important;
  box-shadow: none !important;
}

/* 选择图标 */
.acl-lookup-icon {
  font-size: 20px;
  width: 20px;
  height: 20px !important;
  color: var(--acl-color-text-secondary, #605e5c);
  display: flex !important;
  align-items: center !important;
  justify-content: center !important;
  line-height: 1 !important;
  margin: 0 !important;
  padding: 0 !important;
  transition: color 0.12s ease;
}

.acl-lookup-icon.is-compact {
  font-size: 16px;
  width: 16px;
  height: 16px !important;
}

.acl-lookup-fluent-btn:hover:not(:disabled) .acl-lookup-icon {
  color: var(--acl-color-primary, #0078d4);
}

/* 清空图标 */
.acl-clear-icon {
  font-size: 14px;
  width: 14px;
  height: 14px !important;
  color: var(--acl-color-text-muted, #a19f9d);
  display: flex !important;
  align-items: center !important;
  justify-content: center !important;
  transition: color 0.12s ease;
}

.acl-lookup-icon.is-compact {
  font-size: 16px;
  width: 16px;
  height: 16px !important;
}

.acl-clear-btn:hover:not(:disabled) .acl-clear-icon {
  color: var(--acl-color-danger, #d13438);
}

.acl-selection-field.is-disabled .acl-lookup-icon,
.acl-selection-field.is-disabled .acl-clear-icon {
  color: var(--acl-color-text-disabled, #c8c6c4) !important;
}

.acl-selection-field.is-disabled .acl-lookup-fluent-btn {
  cursor: not-allowed;
}

.acl-selection-error {
  position: absolute;
  top: 100%;
  left: 0;
  font-size: var(--acl-font-size-sm, 11px);
  color: var(--acl-color-danger-text, #a4262c);
  white-space: nowrap;
}
</style>
