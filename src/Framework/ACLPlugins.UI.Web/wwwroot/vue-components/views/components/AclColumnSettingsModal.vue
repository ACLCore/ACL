<template>
  <AclDialog
    :visible="visible"
    title="自定义表格列设置"
    icon="fluent:column-triple-edit-24-regular"
    width="480px"
    height="540px"
    :body-fixed="true"
    :show-footer="true"
    confirm-text="应用并保存"
    cancel-text="取消"
    @update:visible="$emit('update:visible', $event)"
    @close="close"
    @confirm="onApply">
    
    <template #footer-left>
      <fluent-button appearance="transparent" class="acl-footer-btn acl-reset-btn" @click="onReset">
        <iconify-icon slot="start" icon="fluent:arrow-counterclockwise-16-regular"></iconify-icon>
        恢复默认
      </fluent-button>
    </template>

    <div class="acl-column-settings-content">
      <!-- Search & Quick Actions Bar -->
      <div class="acl-settings-search-bar">
        <fluent-text-input
          :value="searchKeyword"
          @input="searchKeyword = $event.target.value"
          placeholder="搜索列名称..."
          class="acl-search-input">
          <iconify-icon slot="start" icon="fluent:search-16-regular"></iconify-icon>
        </fluent-text-input>
        <div class="acl-quick-actions">
          <fluent-button appearance="transparent" class="acl-quick-btn" @click="toggleSelectAll(true)">
            全选
          </fluent-button>
          <fluent-button appearance="transparent" class="acl-quick-btn" @click="toggleSelectAll(false)">
            全不选
          </fluent-button>
        </div>
      </div>

      <!-- Column List (支持鼠标拖拽排序与上下移动) -->
      <div class="acl-column-list">
        <div
          v-for="(col, index) in filteredColumns"
          :key="col.propertyName"
          class="acl-column-item"
          :class="{
            'is-hidden': col.visible === false,
            'is-dragging': dragIndex === index,
            'drag-over': dropTargetIndex === index
          }"
          draggable="true"
          @dragstart="onDragStart(index, $event)"
          @dragover.prevent="onDragOver(index, $event)"
          @dragenter.prevent="onDragEnter(index, $event)"
          @dragleave="onDragLeave(index, $event)"
          @drop="onDrop(index, $event)"
          @dragend="onDragEnd">
          
          <!-- Drag Handle -->
          <span class="acl-drag-handle" title="按住拖拽调整列顺序">
            <iconify-icon icon="fluent:re-order-dots-vertical-24-regular"></iconify-icon>
          </span>

          <!-- Visibility Checkbox -->
          <fluent-checkbox
            :checked="col.visible !== false"
            @change="col.visible = $event.target.checked"
            class="acl-col-checkbox">
          </fluent-checkbox>

          <!-- Column Label -->
          <div class="acl-col-name" :title="col.label || col.propertyName">
            {{ col.label || col.propertyName }}
          </div>

          <!-- Fixed Status Badge / Selector -->
          <div class="acl-pin-actions">
            <fluent-button
              appearance="transparent"
              class="acl-pin-btn"
              :class="{ 'is-active': col.fixed === 'left' }"
              title="固定在左侧"
              @click="togglePin(col, 'left')">
              <iconify-icon icon="fluent:pin-16-regular" :style="{ transform: 'rotate(-45deg)' }"></iconify-icon>
              <span>左固定</span>
            </fluent-button>
            <fluent-button
              appearance="transparent"
              class="acl-pin-btn"
              :class="{ 'is-active': col.fixed === 'right' }"
              title="固定在右侧"
              @click="togglePin(col, 'right')">
              <iconify-icon icon="fluent:pin-16-regular" :style="{ transform: 'rotate(45deg)' }"></iconify-icon>
              <span>右固定</span>
            </fluent-button>
          </div>

          <!-- Reorder Buttons -->
          <div class="acl-order-actions">
            <fluent-button
              appearance="transparent"
              class="acl-order-btn"
              :disabled="index === 0"
              title="上移"
              @click="!(index === 0) && (moveColumn(index, -1))">
              <iconify-icon icon="fluent:arrow-up-16-regular"></iconify-icon>
            </fluent-button>
            <fluent-button
              appearance="transparent"
              class="acl-order-btn"
              :disabled="index === filteredColumns.length - 1"
              title="下移"
              @click="!(index === filteredColumns.length - 1) && (moveColumn(index, 1))">
              <iconify-icon icon="fluent:arrow-down-16-regular"></iconify-icon>
            </fluent-button>
          </div>
        </div>
      </div>
    </div>
  </AclDialog>
</template>

<script>
import AclDialog from '/_content/ACLPlugins.Core/vue-components/AclDialog.vue';

export default {
  name: 'AclColumnSettingsModal',
  components: {
    AclDialog
  },
  props: {
    visible: {
      type: Boolean,
      default: false
    },
    columns: {
      type: Array,
      default: () => []
    }
  },
  emits: ['update:visible', 'apply', 'reset'],
  data() {
    return {
      searchKeyword: '',
      localColumns: [],
      dragIndex: null,
      dropTargetIndex: null
    };
  },
  computed: {
    filteredColumns() {
      if (!this.searchKeyword) return this.localColumns;
      const kw = this.searchKeyword.trim().toLowerCase();
      return this.localColumns.filter(c => 
        (c.label && c.label.toLowerCase().includes(kw)) ||
        (c.propertyName && c.propertyName.toLowerCase().includes(kw))
      );
    }
  },
  watch: {
    visible: {
      immediate: true,
      handler(val) {
        if (val) {
          this.searchKeyword = '';
          this.dragIndex = null;
          this.dropTargetIndex = null;
          this.localColumns = (this.columns || []).map(c => ({
            propertyName: c.propertyName || c.field,
            label: c.label || c.title || c.Title || c.propertyName,
            visible: c.visible !== false,
            fixed: c.fixed || (c.isFixedColumn ? 'left' : null),
            width: c.width
          }));
        }
      }
    }
  },
  methods: {
    close() {
      this.$emit('update:visible', false);
    },
    toggleSelectAll(checked) {
      this.localColumns.forEach(c => { c.visible = checked; });
    },
    togglePin(col, side) {
      if (col.fixed === side) {
        col.fixed = null;
      } else {
        col.fixed = side;
      }
    },
    moveColumn(index, delta) {
      const targetIndex = index + delta;
      if (targetIndex < 0 || targetIndex >= this.localColumns.length) return;
      const item = this.localColumns.splice(index, 1)[0];
      this.localColumns.splice(targetIndex, 0, item);
    },
    onDragStart(index, e) {
      this.dragIndex = index;
      if (e.dataTransfer) {
        e.dataTransfer.effectAllowed = 'move';
        e.dataTransfer.setData('text/plain', String(index));
      }
    },
    onDragOver(index, e) {
      e.preventDefault();
      if (this.dragIndex !== null && this.dragIndex !== index) {
        this.dropTargetIndex = index;
      }
    },
    onDragEnter(index, e) {
      e.preventDefault();
      if (this.dragIndex !== null && this.dragIndex !== index) {
        this.dropTargetIndex = index;
      }
    },
    onDragLeave(index, e) {
      if (this.dropTargetIndex === index) {
        this.dropTargetIndex = null;
      }
    },
    onDrop(targetIndex, e) {
      e.preventDefault();
      if (this.dragIndex !== null && this.dragIndex !== targetIndex) {
        const item = this.localColumns.splice(this.dragIndex, 1)[0];
        this.localColumns.splice(targetIndex, 0, item);
      }
      this.dragIndex = null;
      this.dropTargetIndex = null;
    },
    onDragEnd() {
      this.dragIndex = null;
      this.dropTargetIndex = null;
    },
    onReset() {
      this.$emit('reset');
      this.close();
    },
    onApply() {
      this.$emit('apply', this.localColumns);
      this.close();
    }
  }
};
</script>

<style scoped>
.acl-column-settings-content {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-height: 0;
  height: 100%;
  box-sizing: border-box;
  font-family: var(--acl-font-family, 'Segoe UI', system-ui, sans-serif);
  overflow: hidden;
}

.acl-settings-search-bar {
  padding: 8px 0;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  border-bottom: 1px solid var(--acl-color-border-light, #f0f0f0);
}

.acl-search-input {
  flex: 1;

  height: 26px;
  font-size: 12px;
}

.acl-quick-actions {
  display: flex;
  gap: 4px;
}

.acl-quick-btn {
  height: 24px !important;
  font-size: 11px !important;
  min-width: auto !important;
}

.acl-column-list {
  flex: 1;
  overflow-y: auto;
  padding: 6px 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.acl-column-item {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 5px 8px;
  border-radius: 4px;
  border: 1px solid transparent;
  transition: background-color 0.15s ease, border-color 0.15s ease, opacity 0.15s ease;
  user-select: none;
}

.acl-column-item:hover {
  background-color: var(--acl-color-bg-hover, #f5f7fa);
  border-color: var(--acl-color-border-light, #e2e8f0);
}

.acl-column-item.is-dragging {
  opacity: 0.4;
  background-color: var(--acl-color-bg-hover, #f0f5ff);
  border: 1px dashed var(--acl-color-primary, #0078d4);
}

.acl-column-item.drag-over {
  border-top: 2px solid var(--acl-color-primary, #0078d4);
  background-color: var(--acl-color-bg-selected, #e6f7ff);
}

.acl-column-item.is-hidden {
  opacity: 0.55;
}

.acl-drag-handle {
  cursor: grab;
  color: var(--acl-color-text-secondary, #909399);
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 0 2px;
  font-size: 14px;
}

.acl-drag-handle:active {
  cursor: grabbing;
}

.acl-col-checkbox {
  flex-shrink: 0;
}

.acl-col-name {
  flex: 1;
  font-size: 12px;
  color: var(--acl-color-text-primary, #333333);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.acl-pin-actions {
  display: flex;
  align-items: center;
  gap: 4px;
}

.acl-pin-btn {
  height: 22px !important;
  font-size: 11px !important;
  padding: 0 4px !important;
  min-width: auto !important;
  color: var(--acl-color-text-secondary, #666666);
}

.acl-pin-btn.is-active {
  color: var(--acl-color-primary, #0078d4) !important;
  background-color: var(--acl-color-bg-selected, #e6f7ff) !important;
  font-weight: 600;
}

.acl-order-actions {
  display: flex;
  align-items: center;
  gap: 2px;
}

.acl-order-btn {
  height: 22px !important;
  width: 22px !important;
  min-width: 22px !important;
  padding: 0 !important;
}

.acl-footer-btn {
  height: 26px !important;
  font-size: 12px !important;
  min-width: 60px !important;
}

.acl-reset-btn {
  color: var(--acl-color-danger, #ff4d4f) !important;
}
</style>
