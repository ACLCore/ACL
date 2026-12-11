<template>
  <div class="acl-multi-select-container" ref="containerRef">
    <!-- Trigger input showing selected tags -->
    <div 
      class="acl-multi-select-trigger" 
      :class="{ 'is-disabled': disabled }"
      @click="toggleDropdown">
      
      <div class="acl-selected-tags">
        <fluent-badge 
          v-for="val in selectedArray" 
          :key="val" 
          appearance="filled"
          class="acl-tag">
          <span>{{ getLabel(val) }}</span>
          <span 
            v-if="!disabled"
            class="acl-tag-close" 
            :title="t('移除')"
            @click.stop.prevent="removeValue(val)">✕</span>
        </fluent-badge>
        
        <input 
          ref="inputRef"
          :disabled="disabled"
          v-model="searchQuery" 
          :placeholder="selectedArray.length === 0 ? (placeholder || t('请选择...')) : ''"
          class="acl-search-input"
          @input="onSearchInput"
          @focus="!disabled && (isOpen = true)"
          @keydown.esc.stop="isOpen = false"
          @click.stop />
      </div>

      <div class="acl-arrow-indicator">
        <span class="vxe-icon-arrow-down"></span>
      </div>
    </div>

    <!-- Dropdown overlay -->
    <div v-show="isOpen" class="acl-multi-select-dropdown">
      <div v-if="filteredOptions.length > 0" class="acl-dropdown-list">
        <div 
          v-for="opt in filteredOptions" 
          :key="opt.value" 
          class="acl-dropdown-item"
          :class="{ 'is-selected': isOptionSelected(opt) }"
          @click.stop="toggleValue(opt.value)">
          <fluent-checkbox 
            v-if="multiple"
            :checked="isOptionSelected(opt)"
            :disabled="disabled"
            :aria-label="opt.label"
            @change="toggleValue(opt.value)"
            @click.stop>
          </fluent-checkbox>
          <span class="acl-single-item-label">
            {{ opt.label }}
          </span>
        </div>
      </div>
      <div v-else class="acl-dropdown-empty">
        {{ t('无匹配项') }}
      </div>
    </div>
  </div>
</template>

<script>
export default {
  name: 'AclMultiSelect',
  props: {
    modelValue: {
      type: [String, Number, Boolean, Array],
      default: ''
    },
    options: {
      type: Array,
      default: () => []
    },
    placeholder: {
      type: String,
      default: ''
    },
    disabled: { type: Boolean, default: false },
    multiple: {
      type: Boolean,
      default: false
    }
  },
  emits: ['update:modelValue'],
  data() {
    return {
      isOpen: false,
      searchQuery: ''
    };
  },
  computed: {
    selectedArray() {
      if (this.modelValue === null || this.modelValue === undefined || this.modelValue === '') return [];
      const valStr = String(this.modelValue);
      return valStr.split(',').map(s => s.trim()).filter(Boolean);
    },
    filteredOptions() {
      if (!this.searchQuery) return this.options;
      const query = this.searchQuery.toLowerCase().trim();
      return this.options.filter(opt => 
        String(opt.label || '').toLowerCase().includes(query) || 
        String(opt.value !== undefined ? opt.value : '').toLowerCase().includes(query) ||
        String(opt.key || opt.name || '').toLowerCase().includes(query)
      );
    }
  },
  watch: {
    disabled(value) { if (value) this.isOpen = false; }
  },
  mounted() {
    document.addEventListener('click', this.handleOutsideClick, true);
  },
  beforeUnmount() {
    document.removeEventListener('click', this.handleOutsideClick, true);
  },
  methods: {
    getLabel(value) {
      if (value === null || value === undefined || value === '') return '';
      const valStr = String(value).trim();
      const valLower = valStr.toLowerCase();
      const option = this.options.find(opt => {
        const oValStr = String(opt.value !== undefined ? opt.value : '').trim();
        const oKeyStr = String(opt.key || opt.name || '').trim().toLowerCase();
        const oLabelStr = String(opt.label || '').trim().toLowerCase();
        return oValStr === valStr || oKeyStr === valLower || oLabelStr === valLower;
      });
      return option ? option.label : value;
    },
    isOptionSelected(opt) {
      if (!opt) return false;
      const optValStr = String(opt.value !== undefined ? opt.value : '').trim();
      const optKeyStr = String(opt.key || opt.name || '').trim().toLowerCase();
      return this.selectedArray.some(s => {
        const sStr = String(s).trim();
        const sLower = sStr.toLowerCase();
        return sStr === optValStr || sLower === optKeyStr;
      });
    },
    toggleDropdown() {
      if (this.disabled) return;
      this.isOpen = !this.isOpen;
      if (this.isOpen) {
        this.$nextTick(() => {
          this.$refs.inputRef?.focus();
        });
      }
    },
    onSearchInput() {
      if (this.disabled) return;
      this.isOpen = true;
    },
    toggleValue(val) {
      if (this.disabled) return;
      const valStr = String(val);
      if (this.multiple) {
        let arr = [...this.selectedArray];
        const index = arr.findIndex(s => String(s) === valStr);
        if (index > -1) {
          arr.splice(index, 1);
        } else {
          arr.push(valStr);
        }
        this.$emit('update:modelValue', arr.join(','));
      } else {
        const currentVal = this.selectedArray[0];
        const option = this.options.find(o => String(o.value) === valStr || String(o.key || o.name || '').toLowerCase() === valStr.toLowerCase());
        const targetVal = option && option.value !== undefined ? option.value : val;
        // Preserve boolean values and string IDs exactly as declared by the option.
        
        if (String(currentVal) === valStr || (option && String(currentVal) === String(option.value))) {
          this.$emit('update:modelValue', null);
        } else {
          this.$emit('update:modelValue', targetVal);
        }
        this.isOpen = false;
        this.searchQuery = '';
      }
    },
    removeValue(val) {
      if (this.disabled) return;
      const targetStr = String(val);
      let arr = this.selectedArray.map(s => String(s));
      const index = arr.findIndex(item => item === targetStr);
      if (index > -1) {
        arr.splice(index, 1);
        const newValue = this.multiple ? arr.join(',') : (arr.length > 0 ? arr[0] : null);
        this.$emit('update:modelValue', newValue);
      } else if (!this.multiple) {
        this.$emit('update:modelValue', null);
      }
    },
    handleOutsideClick(e) {
      if (this.$refs.containerRef && !this.$refs.containerRef.contains(e.target)) {
        this.isOpen = false;
        this.searchQuery = '';
      }
    }
  }
}
</script>

<style scoped>
.acl-multi-select-container {
  position: relative;
  width: 100%;
  box-sizing: border-box;
  font-family: var(--acl-font-family, sans-serif);
}

.acl-multi-select-trigger {
  min-height: var(--acl-control-height, 26px);
  background: var(--acl-color-bg-editor, #ffffff);
  border: 1px solid var(--acl-color-border, #ccc);
  border-radius: 4px;
  padding: 2px 30px 2px var(--acl-control-padding-x, 6px);
  box-sizing: border-box;
  cursor: pointer;
  display: flex;
  align-items: center;
  position: relative;
}

.acl-multi-select-trigger.is-disabled {
  background: var(--acl-color-bg-page);
  cursor: not-allowed;
  opacity: 0.7;
}

.acl-selected-tags {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  align-items: center;
  width: 100%;
}

.acl-tag {
  cursor: pointer;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 2px 6px;
  font-size: 12px;
  border-radius: 2px;
}

.acl-tag-close {
  font-size: 10px;
  margin-left: 2px;
  opacity: 0.7;
}
.acl-tag-close:hover {
  opacity: 1;
}

.acl-search-input {
  border: none;
  background: transparent;
  outline: none;
  font-size: var(--acl-control-font-size, 12px);
  padding: 0;
  line-height: 20px;
  font-family: inherit;
  flex: 1;
  min-width: 50px;
  color: var(--acl-color-text-primary, #333);
}

.acl-arrow-indicator {
  position: absolute;
  right: 8px;
  top: 50%;
  transform: translateY(-50%);
  pointer-events: none;
  opacity: 0.6;
  font-size: 12px;
}

.acl-multi-select-dropdown {
  position: absolute;
  top: 100%;
  left: 0;
  right: 0;
  margin-top: 4px;
  background: var(--acl-color-bg-card, #ffffff);
  border: 1px solid var(--acl-color-border-light, #ddd);
  border-radius: 4px;
  box-shadow: 0 4px 12px rgba(0, 0, 0, 0.15);
  max-height: 200px;
  overflow-y: auto;
  z-index: 10000;
  box-sizing: border-box;
}

.acl-dropdown-list {
  padding: 4px 0;
}

.acl-dropdown-item {
  display: flex;
  align-items: center;
  gap: 8px;
  box-sizing: border-box;
  min-height: 24px;
  padding: 4px var(--acl-control-padding-x, 6px);
  font-size: var(--acl-control-font-size, 12px);
  cursor: pointer;
  transition: background-color 0.15s;
}

.acl-dropdown-item:hover {
  background-color: var(--acl-color-bg-hover, #f3f2f1);
}

.acl-dropdown-empty {
  padding: 12px;
  text-align: center;
  color: var(--acl-color-text-muted, #999);
  font-size: var(--acl-control-font-size, 12px);
}
</style>
