<template>
  <div class="acl-attachments">
    <div class="acl-attachments-bar">
      <input ref="fileInput" type="file" hidden @change="onFile" />
      <fluent-button appearance="primary" size="small" :disabled="!canEdit || uploading" @click="!(!canEdit || uploading) && (pick($event))">上传</fluent-button>
      <span v-if="!canEdit" class="acl-attachments-hint">请先选择一条记录</span>
      <span v-else-if="uploading" class="acl-attachments-hint">上传中…</span>
    </div>
    <ul class="acl-attachments-list">
      <li v-for="row in items" :key="row.id" class="acl-attachments-row">
        <button type="button" class="acl-attachments-name" @click="preview(row)">{{ row.fileName }}</button>
        <span class="acl-attachments-meta">{{ formatSize(row.sizeBytes) }}</span>
        <fluent-button appearance="transparent" size="small" :disabled="!canEdit" @click="!(!canEdit) && (remove(row))">删除</fluent-button>
      </li>
      <li v-if="!items.length && canEdit" class="acl-attachments-empty">{{ loading ? '加载中…' : '暂无附件' }}</li>
    </ul>
  </div>
</template>

<script>
import { openAttachmentPreview } from './attachmentPreview.js';

export default {
  name: 'AclAttachments',
  emits: ['changed'],
  props: {
    ownerType: { type: String, default: '' },
    ownerId: { type: [Number, String], default: null }
  },
  data() {
    return { items: [], loading: false, uploading: false, reloadSeq: 0 };
  },
  computed: {
    canEdit() {
      return !!(this.ownerType && this.ownerId && this.ownerId !== '0' && this.ownerId !== 0);
    }
  },
  watch: {
    ownerType() { this.reload(); },
    ownerId() { this.reload(); }
  },
  mounted() { this.reload(); },
  methods: {
    preview(row) {
      openAttachmentPreview(row);
    },
    formatSize(n) {
      const v = Number(n) || 0;
      if (v < 1024) return `${v} B`;
      if (v < 1024 * 1024) return `${(v / 1024).toFixed(1)} KB`;
      return `${(v / (1024 * 1024)).toFixed(1)} MB`;
    },
    pick() {
      this.$refs.fileInput?.click();
    },
    async onFile(e) {
      const file = e.target.files && e.target.files[0];
      e.target.value = '';
      if (!file || !this.canEdit) return;
      this.uploading = true;
      try {
        const form = new FormData();
        form.append('file', file);
        const res = await fetch(`/api/attachments/${encodeURIComponent(this.ownerType)}/${encodeURIComponent(this.ownerId)}`, {
          method: 'POST',
          body: form
        });
        const json = await res.json().catch(() => null);
        if (!res.ok || json?.success === false || json?.isSuccess === false) {
          this.$toast?.error(json?.error?.message || json?.message || json?.errorMessage || '上传失败');
          return;
        }
        await this.reload();
        this.$emit('changed');
      } finally {
        this.uploading = false;
      }
    },
    async reload() {
      const seq = ++this.reloadSeq;
      if (!this.canEdit) {
        this.items = [];
        this.loading = false;
        return;
      }
      this.loading = true;
      try {
        const res = await fetch(`/api/attachments/${encodeURIComponent(this.ownerType)}/${encodeURIComponent(this.ownerId)}`);
        if (seq !== this.reloadSeq) return;
        const json = await res.json().catch(() => null);
        const body = json?.data ?? json;
        this.items = Array.isArray(body) ? body : (body?.items || body?.Items || []);
      } finally {
        if (seq === this.reloadSeq) this.loading = false;
      }
    },
    async remove(row) {
      if (!row?.id) return;
      const ok = await this.$dialog?.confirm('删除确认', `确定要删除附件「${row.fileName}」吗？`);
      if (!ok) return;
      const res = await fetch(`/api/attachments/${encodeURIComponent(row.id)}`, { method: 'DELETE' });
      const json = await res.json().catch(() => null);
      if (!res.ok || json?.success === false || json?.isSuccess === false) {
        this.$toast?.error(json?.error?.message || json?.message || json?.errorMessage || '删除失败');
        return;
      }
      await this.reload();
      this.$emit('changed');
    }
  }
};
</script>

<style scoped>
.acl-attachments {
  height: 100%;
  min-height: 0;
  display: flex;
  flex-direction: column;
  padding: var(--acl-spacing-sm, 8px);
  overflow: auto;
}
.acl-attachments-bar {
  display: flex;
  align-items: center;
  gap: var(--acl-spacing-sm, 8px);
  margin-bottom: var(--acl-spacing-sm, 8px);
}
.acl-attachments-hint,
.acl-attachments-meta,
.acl-attachments-empty {
  color: var(--acl-color-text-secondary, #666);
  font-size: var(--acl-font-size-sm, 12px);
}
.acl-attachments-list {
  list-style: none;
  margin: 0;
  padding: 0;
}
.acl-attachments-row {
  display: flex;
  align-items: center;
  gap: var(--acl-spacing-sm, 8px);
  padding: var(--acl-spacing-xs, 4px) 0;
  border-bottom: 1px solid var(--acl-color-border-light, #eee);
}
.acl-attachments-name {
  flex: 1 1 auto;
  min-width: 0;
  padding: 0;
  border: 0;
  background: transparent;
  text-align: left;
  font: inherit;
  color: var(--acl-color-primary);
  cursor: pointer;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.acl-attachments-name:hover {
  text-decoration: underline;
}
</style>
