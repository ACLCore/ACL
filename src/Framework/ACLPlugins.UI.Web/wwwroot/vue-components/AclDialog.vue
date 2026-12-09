<template>
  <Teleport to="body">
    <div
      v-if="visible"
      v-bind="$attrs"
      :id="dialogId"
      class="acl-dialog-backdrop"
      @mousedown.self="emitClose"
      @keydown.esc="emitClose">
      <div
        class="acl-dialog-panel"
        role="dialog"
        aria-modal="true"
        :aria-label="title"
        :class="{ 'is-overflow-visible': overflowVisible }"
        :style="panelStyle"
        tabindex="-1"
        @mousedown.stop
        @click.stop>
        <div v-if="showHeader" class="acl-dialog-header">
          <div class="acl-dialog-title-group">
            <iconify-icon v-if="icon" :icon="icon" width="18" height="18" class="acl-dialog-icon"></iconify-icon>
            <span class="acl-dialog-title">{{ title }}</span>
            <span v-if="subtitle" class="acl-dialog-subtitle">{{ subtitle }}</span>
          </div>
          <fluent-button appearance="transparent" class="acl-dialog-close" aria-label="关闭" @click="emitClose">
            <iconify-icon icon="fluent:dismiss-24-regular" width="16" height="16"></iconify-icon>
          </fluent-button>
        </div>

        <div v-if="$slots.toolbar" class="acl-dialog-toolbar">
          <slot name="toolbar"></slot>
        </div>

        <div class="acl-dialog-body" :class="{ 'acl-dialog-body--fixed': bodyFixed, 'acl-dialog-body--unframed': !showHeader && !showFooter }">
          <slot></slot>
        </div>

        <div v-if="showFooter" class="acl-dialog-footer">
          <slot name="footer">
            <div class="acl-dialog-footer-inner">
              <div class="acl-dialog-footer-left">
                <slot name="footer-left"></slot>
              </div>
              <div class="acl-dialog-footer-actions">
                <fluent-button appearance="secondary" @click="emitClose">{{ cancelText }}</fluent-button>
                <fluent-button
                  appearance="primary"
                  :disabled="confirmDisabled || confirmLoading"
                  @click="!(confirmDisabled || confirmLoading) && ($emit('confirm'))">
                  {{ confirmLoading ? confirmLoadingText : confirmText }}
                </fluent-button>
              </div>
            </div>
          </slot>
        </div>
      </div>
    </div>
  </Teleport>
</template>

<script>
export default {
  name: 'AclDialog',
  inheritAttrs: false,
  emits: ['update:visible', 'close', 'confirm'],
  props: {
    visible: { type: Boolean, default: true },
    dialogId: { type: String, default: 'acl-dialog' },
    title: { type: String, default: '' },
    subtitle: { type: String, default: '' },
    icon: { type: String, default: '' },
    width: { type: String, default: 'var(--acl-dialog-width, 780px)' },
    height: { type: String, default: 'auto' },
    maxHeight: { type: String, default: '85vh' },
    showHeader: { type: Boolean, default: true },
    showFooter: { type: Boolean, default: true },
    cancelText: { type: String, default: '取消' },
    confirmText: { type: String, default: '确定' },
    confirmLoadingText: { type: String, default: '保存中...' },
    confirmLoading: { type: Boolean, default: false },
    confirmDisabled: { type: Boolean, default: false },
    bodyFixed: { type: Boolean, default: false },
    overflowVisible: { type: Boolean, default: false }
  },
  computed: {
    panelStyle() {
      const style = {
        width: this.width,
        maxWidth: '92vw',
        maxHeight: this.maxHeight
      };
      if (this.height && this.height !== 'auto') {
        style.height = this.height;
      }
      return style;
    }
  },
  watch: {
    visible: {
      immediate: true,
      handler(val) {
        if (val) this.$nextTick(() => this.focusPanel());
      }
    }
  },
  methods: {
    focusPanel() {
      const panel = document.querySelector(`#${this.dialogId} .acl-dialog-panel`);
      panel?.focus?.();
    },
    emitClose() {
      this.$emit('update:visible', false);
      this.$emit('close');
    }
  }
};
</script>

<style>
.acl-dialog-backdrop {
  position: fixed;
  inset: 0;
  z-index: var(--acl-dialog-z-index, 100000);
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--acl-dialog-overlay-bg, rgba(0, 0, 0, 0.45));
  box-sizing: border-box;
}

.acl-dialog-panel {
  display: flex;
  flex-direction: column;
  min-height: 0;
  background: var(--acl-color-bg-card, #ffffff);
  border-radius: 6px;
  border: 1px solid var(--acl-color-border-light, #d0d7de);
  box-shadow: 0 16px 48px rgba(0, 0, 0, 0.22);
  overflow: hidden;
  font-family: var(--acl-font-family, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif);
  box-sizing: border-box;
  outline: none;
}

.acl-dialog-panel.is-overflow-visible,
.acl-dialog-panel.is-overflow-visible .acl-dialog-body {
  overflow: visible;
}

.acl-dialog-panel fluent-listbox {
  z-index: calc(var(--acl-dialog-z-index, 100000) + 10) !important;
}

.acl-dialog-header {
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

.acl-dialog-title-group {
  display: flex;
  align-items: center;
  gap: var(--acl-gap-sm, 6px);
  min-width: 0;
}

.acl-dialog-icon {
  color: var(--acl-color-primary, #0078d4);
  flex-shrink: 0;
}

.acl-dialog-title {
  font-size: var(--acl-dialog-title-size, 13px);
  font-weight: 600;
  color: var(--acl-color-text-primary, #0f172a);
  white-space: nowrap;
}

.acl-dialog-subtitle {
  font-size: var(--acl-font-size-base, 12px);
  font-weight: 600;
  color: var(--acl-color-primary, #0078d4);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.acl-dialog-close {
  min-width: 28px !important;
  height: 28px !important;
  padding: 0 !important;
  background: transparent !important;
  background-color: transparent !important;
  border: none !important;
  outline: none !important;
  box-shadow: none !important;
  border-radius: var(--acl-btn-border-radius);
}

.acl-dialog-close:hover {
  background: var(--acl-color-border-light) !important;
  background-color: var(--acl-color-border-light) !important;
}

.acl-dialog-close:focus,
.acl-dialog-close:focus-visible {
  outline: none !important;
  border: none !important;
  box-shadow: none !important;
}

.acl-dialog-toolbar {
  display: flex;
  align-items: center;
  gap: var(--acl-gap-xs, 4px);
  padding: var(--acl-gap-sm, 6px) var(--acl-gap-xl, 16px);
  border-bottom: 1px solid var(--acl-color-border-light, #e2e8f0);
  background: var(--acl-color-bg-card, #ffffff);
  flex-shrink: 0;
}

.acl-dialog-body {
  flex: 1 1 auto;
  overflow-y: auto;
  overflow-x: hidden;
  padding: var(--acl-dialog-padding, 12px 16px);
  min-height: 0;
  box-sizing: border-box;
}

.acl-dialog-body--unframed {
  padding: 0;
}

.acl-dialog-body--fixed {
  overflow: hidden !important;
  display: flex !important;
  flex-direction: column !important;
}

.acl-dialog-footer {
  flex-shrink: 0;
  padding: 10px 16px;
  border-top: 1px solid var(--acl-color-border-light, #e2e8f0);
  background: var(--acl-color-bg-hover, #f8fafc);
  box-sizing: border-box;
}

.acl-dialog-footer-inner {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--acl-gap-md, 8px);
}

.acl-dialog-footer-left {
  display: flex;
  align-items: center;
  gap: var(--acl-gap-xs, 4px);
}

.acl-dialog-footer-actions {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: var(--acl-gap-md, 8px);
  margin-left: auto;
}
</style>
