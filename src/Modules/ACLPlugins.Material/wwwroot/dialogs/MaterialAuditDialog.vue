<template>
  <div v-if="open" class="acl-audit-modal-backdrop" @click.self="closeModal">
    <div class="acl-audit-modal-panel">
      
      <!-- Header -->
      <div class="acl-audit-modal-header">
        <div class="acl-audit-modal-title-group">
          <iconify-icon icon="fluent:document-checkmark-20-regular" class="acl-audit-modal-icon"></iconify-icon>
          <span class="acl-audit-modal-title">物料审核</span>
          <span class="acl-audit-modal-subtitle">审核判定与意见录入</span>
        </div>
        <fluent-button appearance="transparent" class="acl-audit-modal-close" aria-label="关闭" @click="closeModal">
          <iconify-icon icon="fluent:dismiss-16-regular"></iconify-icon>
        </fluent-button>
      </div>

      <!-- Body -->
      <div class="acl-audit-modal-body">
        
        <!-- 物料基本信息卡片（物料编码 + 物料名称） -->
        <div class="acl-audit-info-box">
          <div class="acl-audit-info-row">
            <span class="acl-audit-label">物料编码：</span>
            <span class="acl-audit-value font-mono">{{ itemCode || '-' }}</span>
          </div>
          <div class="acl-audit-info-row">
            <span class="acl-audit-label">物料名称：</span>
            <span class="acl-audit-value font-bold">{{ itemName || '-' }}</span>
          </div>
        </div>

        <!-- 审核判定 -->
        <div class="acl-audit-form-group">
          <label class="acl-audit-field-label">审核结果：</label>
          <div class="acl-audit-radio-group">
            <label class="acl-audit-radio-item is-pass">
              <input type="radio" value="pass" v-model="decision" />
              <span>✓ 审核通过</span>
            </label>
            <label class="acl-audit-radio-item is-reject">
              <input type="radio" value="reject" v-model="decision" />
              <span>✕ 驳回不通过</span>
            </label>
          </div>
        </div>

        <!-- 审核意见 -->
        <div class="acl-audit-form-group">
          <label class="acl-audit-field-label">审核意见 / 批注：</label>
          <textarea
            v-model="opinion"
            class="acl-audit-textarea"
            rows="3"
            placeholder="请输入审核批注意见（可选）..."></textarea>
        </div>

      </div>

      <!-- Footer -->
      <div class="acl-audit-modal-footer">
        <fluent-button appearance="secondary" @click="closeModal">取消</fluent-button>
        <fluent-button appearance="primary" :disabled="submitting" @click="!(submitting) && (submitAudit($event))">
          {{ submitting ? '提交中...' : (decision === 'pass' ? '确认通过' : '确认驳回') }}
        </fluent-button>
      </div>

    </div>
  </div>
</template>

<script>
export default {
  name: 'MaterialAuditDialog',
  props: {
    itemCode: { type: String, default: '' },
    itemName: { type: String, default: '' },
    onConfirmed: { type: Function, default: null },
    onRequestClose: { type: Function, default: null }
  },
  data() {
    return {
      open: true,
      decision: 'pass',
      opinion: '',
      submitting: false
    };
  },
  methods: {
    closeModal() {
      this.open = false;
      this.onRequestClose?.();
    },
    async submitAudit() {
      if (this.submitting) return;
      this.submitting = true;
      try {
        await this.onConfirmed?.({
          decision: this.decision,
          opinion: this.opinion
        });
        this.closeModal();
      } catch (err) {
        console.error('审核提交失败:', err);
      } finally {
        this.submitting = false;
      }
    }
  }
};
</script>

<style scoped>
.acl-audit-modal-backdrop {
  position: fixed;
  inset: 0;
  z-index: 100000;
  display: flex;
  align-items: center;
  justify-content: center;
  background: rgba(0, 0, 0, 0.45);
  box-sizing: border-box;
}

.acl-audit-modal-panel {
  width: 520px;
  max-width: 92vw;
  background: var(--acl-color-bg-card, #ffffff);
  border-radius: 6px;
  border: 1px solid var(--acl-color-border-light, #d0d7de);
  box-shadow: 0 16px 48px rgba(0, 0, 0, 0.22);
  display: flex;
  flex-direction: column;
  overflow: hidden;
  font-family: var(--acl-font-family, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif);
}

.acl-audit-modal-header {
  height: 40px;
  padding: 0 16px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  border-bottom: 1px solid var(--acl-color-border-light, #e2e8f0);
  background: var(--acl-color-bg-hover, #f8fafc);
  flex-shrink: 0;
}

.acl-audit-modal-title-group {
  display: flex;
  align-items: center;
  gap: 8px;
}

.acl-audit-modal-icon {
  font-size: 16px;
  color: var(--acl-color-primary, #0078d4);
}

.acl-audit-modal-title {
  font-size: 13px;
  font-weight: 600;
  color: var(--acl-color-text-primary, #0f172a);
}

.acl-audit-modal-subtitle {
  font-size: 11px;
  color: var(--acl-color-text-muted, #94a3b8);
}

.acl-audit-modal-close {
  min-width: 28px !important;
  height: 28px !important;
  padding: 0 !important;
  background: transparent !important;
}

.acl-audit-modal-body {
  padding: 16px 20px;
  display: flex;
  flex-direction: column;
  gap: 14px;
  font-size: 12px;
}

.acl-audit-info-box {
  background: var(--acl-color-bg-hover, #f8fafc);
  border: 1px solid var(--acl-color-border-light, #e2e8f0);
  border-radius: 4px;
  padding: 10px 14px;
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.acl-audit-info-row {
  display: grid;
  grid-template-columns: 75px 1fr;
  align-items: center;
  gap: 8px;
}

.acl-audit-label {
  color: var(--acl-color-text-secondary, #64748b);
  font-weight: 500;
}

.acl-audit-value {
  color: var(--acl-color-text-primary, #0f172a);
}

.font-mono {
  font-family: monospace;
  font-weight: 600;
  color: var(--acl-color-primary, #0078d4);
}

.font-bold {
  font-weight: 600;
}

.acl-audit-form-group {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.acl-audit-field-label {
  font-weight: 600;
  color: var(--acl-color-text-primary, #333333);
}

.acl-audit-radio-group {
  display: flex;
  gap: 20px;
  align-items: center;
}

.acl-audit-radio-item {
  display: flex;
  align-items: center;
  gap: 6px;
  cursor: pointer;
  font-weight: 600;
}

.acl-audit-radio-item.is-pass span {
  color: var(--acl-color-success, #107c10);
}

.acl-audit-radio-item.is-reject span {
  color: var(--acl-color-danger, #d13438);
}

.acl-audit-textarea {
  width: 100%;
  box-sizing: border-box;
  padding: 8px 10px;
  border: 1px solid var(--acl-color-border, #d9d9d9);
  border-radius: 4px;
  outline: none;
  font-family: inherit;
  font-size: 12px;
  resize: vertical;
  line-height: 1.5;
}

.acl-audit-textarea:focus {
  border-color: var(--acl-color-primary, #0078d4);
  box-shadow: 0 0 0 1px var(--acl-color-primary, #0078d4);
}

.acl-audit-modal-footer {
  height: 48px;
  padding: 0 16px;
  border-top: 1px solid var(--acl-color-border-light, #e2e8f0);
  background: var(--acl-color-bg-hover, #f8fafc);
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 8px;
  flex-shrink: 0;
}
</style>
