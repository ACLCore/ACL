<template>
  <Teleport to="body">
    <AclDialog
      :visible="visible"
      :show-header="false"
      :show-footer="false"
      :body-fixed="true"
      dialog-id="acl-import-data-dialog"
      :title="dialogTitle"
      :width="isPreviewMode ? '920px' : '680px'"
      max-height="85vh"
      @close="close">

      <div class="acl-import-container" :class="{ 'is-preview-mode': isPreviewMode }">
        <!-- 1. Header Bar -->
        <div class="acl-import-header">
          <div class="acl-import-header-title">
            <iconify-icon icon="fluent:arrow-upload-20-regular" class="acl-import-title-icon"></iconify-icon>
            <span class="title-text">{{ dialogTitle }}</span>
          </div>
          <fluent-button appearance="transparent" class="acl-import-close-btn" :aria-label="t('关闭')" @click="close">
            <iconify-icon icon="fluent:dismiss-16-regular"></iconify-icon>
          </fluent-button>
        </div>

        <!-- Status / Error Alert Banner -->
        <div v-if="statusMessage" class="acl-status-banner" :class="'is-' + statusIntent">
          <iconify-icon :icon="statusIntent === 'error' ? 'fluent:error-circle-20-regular' : 'fluent:info-20-regular'"></iconify-icon>
          <span>{{ statusMessage }}</span>
        </div>

        <!-- 2. Step 1: Upload & DropZone (紧凑优雅) -->
        <div v-if="!isPreviewMode && !isImportCompleted" class="import-step-upload">
          <div class="import-section">
            <fluent-button appearance="primary" class="acl-download-btn" :disabled="isAnalyzing" @click="!(isAnalyzing) && (downloadTemplate($event))">
              <iconify-icon slot="start" icon="fluent:arrow-download-16-regular"></iconify-icon>
              {{ t('下载模板') }}
            </fluent-button>
            <span class="import-hint">{{ t('请按照下载的模板列格式填入数据后再行导入') }}</span>
          </div>

          <div class="dropzone-container">
            <div
              class="acl-dropzone"
              :class="{ 'is-dragover': isDragOver, 'is-disabled': isAnalyzing }"
              @dragover.prevent="onDragOver"
              @dragleave.prevent="isDragOver = false"
              @drop.prevent="onDrop"
              @click="triggerFileInput">
              
              <input
                ref="fileInputRef"
                type="file"
                accept=".xlsx,.xls,.csv"
                style="display: none;"
                @change="onFileChange" />

              <div v-if="!isAnalyzing" class="acl-dropzone-content">
                <iconify-icon icon="fluent:document-arrow-up-24-regular" class="acl-dropzone-icon"></iconify-icon>
                <div class="acl-dropzone-primary">
                  {{ isDragOver ? t('松开鼠标立即开始解析预览') : t('点击选择或直接将 Excel 文件拖拽至此处') }}
                </div>
                <div class="acl-dropzone-secondary">{{ t('支持 .xlsx / .xls / .csv 格式，单文件最大支持 50MB') }}</div>
              </div>

              <div v-else class="analyzing-overlay">
                <fluent-spinner></fluent-spinner>
                <span class="analyzing-text">{{ t('正在解析文件并进行数据预校验，请稍候...') }}</span>
              </div>
            </div>
          </div>
        </div>

        <!-- 3. Step 2: Spreadsheet Preview & Validation Results -->
        <div v-else-if="isPreviewMode && !isImportCompleted" class="import-step-preview">
          <div class="preview-header-bar">
            <div class="preview-summary">
              <span class="file-name-pill" :title="currentFileName">
                <iconify-icon icon="fluent:document-table-20-regular" style="vertical-align: -2px; margin-right: 4px;"></iconify-icon>
                {{ currentFileName }}
              </span>
              <span class="stat-valid">✔ {{ t('校验通过: {0} 条', validCount) }}</span>
              <span v-if="invalidCount > 0" class="stat-invalid">✖ {{ t('校验失败: {0} 条', invalidCount) }}</span>
            </div>

            <div class="preview-header-actions">
              <fluent-button appearance="transparent" :disabled="isCommitting" @click="!(isCommitting) && (resetToUpload($event))">
                <iconify-icon slot="start" icon="fluent:arrow-counterclockwise-16-regular"></iconify-icon>
                {{ t('重新选择') }}
              </fluent-button>
            </div>
          </div>

          <!-- Preview Table Container (可拖动列宽，唯一滚动区域) -->
          <div class="failed-table-wrapper">
            <table class="acl-failed-preview-table">
              <thead>
                <tr>
                  <th class="col-status" :style="{ width: columnWidths['col_status'] || '65px', minWidth: '55px' }">
                    {{ t('状态') }}
                    <span class="col-resizer" @mousedown.stop.prevent="startColumnResize($event, 'col_status')"></span>
                  </th>
                  <th class="col-index" :style="{ width: columnWidths['col_index'] || '75px', minWidth: '65px' }">
                    {{ t('行号') }}
                    <span class="col-resizer" @mousedown.stop.prevent="startColumnResize($event, 'col_index')"></span>
                  </th>
                  <th class="col-reason" :style="{ width: columnWidths['col_reason'] || '180px', minWidth: '120px' }">
                    {{ t('校验结果') }}
                    <span class="col-resizer" @mousedown.stop.prevent="startColumnResize($event, 'col_reason')"></span>
                  </th>
                  <th
                    v-for="h in dynamicHeaders"
                    :key="h"
                    class="col-data"
                    :style="{ width: columnWidths[h] || '120px', minWidth: '80px' }">
                    {{ h }}
                    <span class="col-resizer" @mousedown.stop.prevent="startColumnResize($event, h)"></span>
                  </th>
                </tr>
              </thead>
              <tbody>
                <tr v-if="previewRows.length === 0">
                  <td :colspan="dynamicHeaders.length + 3" class="empty-table-cell">
                    {{ emptyPreviewMessage }}
                  </td>
                </tr>
                <tr
                  v-for="row in pagedRows"
                  :key="row.rowIndex"
                  :class="{ 'row-valid': row.isValid, 'row-invalid': !row.isValid }">
                  <td class="col-status">
                    <span class="tag-badge" :class="row.isValid ? 'tag-valid' : 'tag-invalid'">
                      {{ row.isValid ? t('通过') : t('失败') }}
                    </span>
                  </td>
                  <td class="col-index">{{ t('第 {0} 行', row.rowIndex) }}</td>
                  <td class="col-reason" :title="row.isValid ? t('校验通过') : row.errorReason">
                    {{ row.isValid ? t('校验通过') : row.errorReason }}
                  </td>
                  <td
                    v-for="h in dynamicHeaders"
                    :key="h"
                    class="col-data"
                    :title="(row.rowData && row.rowData[h] !== undefined) ? row.rowData[h] : ''">
                    {{ (row.rowData && row.rowData[h] !== undefined) ? row.rowData[h] : '' }}
                  </td>
                </tr>
              </tbody>
            </table>
          </div>

          <!-- Pagination Bar (带条数切换与平滑翻页) -->
          <div v-if="previewRows.length > 0" class="preview-pagination-bar">
            <span class="pagination-info">{{ t('共 {0} 条记录', previewRows.length) }}</span>
            <div class="pagination-actions">
              <select v-model.number="pageSize" class="acl-page-size-select" @change="currentPage = 1">
                <option :value="25">{{ t('{0}条/页', 25) }}</option>
                <option :value="50">{{ t('{0}条/页', 50) }}</option>
                <option :value="100">{{ t('{0}条/页', 100) }}</option>
                <option :value="500">{{ t('{0}条/页', 500) }}</option>
              </select>
              <fluent-button
                appearance="transparent"
                :disabled="currentPage <= 1"
                @click="!(currentPage <= 1) && (currentPage--)">
                <iconify-icon slot="start" icon="fluent:chevron-left-16-regular"></iconify-icon>
              </fluent-button>
              <span class="pagination-page-text">{{ currentPage }} / {{ totalPages }}</span>
              <fluent-button
                appearance="transparent"
                :disabled="currentPage >= totalPages"
                @click="!(currentPage >= totalPages) && (currentPage++)">
                <iconify-icon slot="start" icon="fluent:chevron-right-16-regular"></iconify-icon>
              </fluent-button>
            </div>
          </div>
        </div>

        <!-- 4. Step 3: Complete Container -->
        <div v-else-if="isImportCompleted" class="complete-container">
          <iconify-icon icon="fluent:checkmark-circle-48-filled" class="complete-success-icon"></iconify-icon>
          <h3 class="complete-title">{{ t('数据导入处理完成') }}</h3>
          <div class="complete-desc">
            {{ t('成功导入 {0} 条', committedSuccessCount) }}
            <span v-if="committedFailedCount > 0">，{{ t('失败 {0} 条', committedFailedCount) }}</span>
          </div>

          <div v-if="committedFailedCount > 0" style="margin-top: 18px;">
            <fluent-button appearance="primary" @click="exportFailedData">
              <iconify-icon slot="start" icon="fluent:arrow-download-16-regular"></iconify-icon>
              {{ t('导出导入失败数据 Excel') }}
            </fluent-button>
          </div>
        </div>

        <!-- 5. Footer (永远固定可见，绝不脱离视野) -->
        <div class="acl-import-footer">
          <div class="acl-footer-left">
            <fluent-button
              v-if="isPreviewMode && !isImportCompleted && invalidCount > 0"
              appearance="transparent"
              class="acl-export-failed-btn"
              @click="exportFailedData">
              <iconify-icon slot="start" icon="fluent:arrow-download-16-regular"></iconify-icon>
              {{ t('导出失败数据 ({0})', invalidCount) }}
            </fluent-button>
          </div>

          <div class="acl-footer-actions">
            <fluent-button appearance="secondary" @click="close">
              {{ isImportCompleted ? t('关闭') : t('取消') }}
            </fluent-button>
            <fluent-button
              v-if="isPreviewMode && !isImportCompleted"
              appearance="primary"
              :disabled="isConfirmDisabled"
              :loading="isCommitting"
              @click="!(isConfirmDisabled) && (handleDialogConfirm($event))">
              <iconify-icon slot="start" icon="fluent:arrow-upload-16-regular"></iconify-icon>
              {{ isCommitting ? t('正在导入入库...') : confirmButtonText }}
            </fluent-button>
            <fluent-button
              v-else-if="isImportCompleted"
              appearance="primary"
              @click="finishImport">
              {{ t('完成') }}
            </fluent-button>
          </div>
        </div>
      </div>
    </AclDialog>
  </Teleport>
</template>

<script>
import AclDialog from '/_content/ACLPlugins.Core/vue-components/AclDialog.vue';
import { fileNameFromDisposition } from '../helpers/entityListData.js';
export default {
  name: 'AclImportModal',
  components: { AclDialog },
  props: {
    visible: {
      type: Boolean,
      default: false
    },
    entityName: {
      type: String,
      required: true
    },
    domainName: {
      type: String,
      default: ''
    },
    viewCode: {
      type: String,
      default: ''
    }
  },
  emits: ['update:visible', 'refresh'],
  data() {
    return {
      isDragOver: false,
      isAnalyzing: false,
      isCommitting: false,
      isPreviewMode: false,
      isImportCompleted: false,

      currentFileName: '',
      selectedFile: null,
      statusMessage: '',
      statusIntent: 'info',

      totalCount: 0,
      validCount: 0,
      invalidCount: 0,
      dynamicHeaders: [],
      previewRows: [],
      validRowIndexes: [],
      failedRowsList: [],
      columnWidths: {},

      committedSuccessCount: 0,
      committedFailedCount: 0,

      currentPage: 1,
      pageSize: 25
    };
  },
  computed: {
    dialogTitle() {
      const name = this.domainName || this.entityName;
      if (this.isImportCompleted) return this.t('导入完成 · {0}', name);
      if (this.isPreviewMode) return this.t('数据预校验预览 · {0}', name);
      return this.t('批量导入数据 · {0}', name);
    },
    confirmButtonText() {
      if (this.isImportCompleted) return this.t('完成');
      if (this.isPreviewMode) return this.t('确认导入');
      return this.t('下一步');
    },
    isConfirmDisabled() {
      if (this.isImportCompleted) return false;
      if (!this.isPreviewMode) return true;
      return this.validCount === 0 || this.isCommitting;
    },
    totalPages() {
      return Math.max(1, Math.ceil(this.previewRows.length / this.pageSize));
    },
    pagedRows() {
      const start = (this.currentPage - 1) * this.pageSize;
      return this.previewRows.slice(start, start + this.pageSize);
    },
    emptyPreviewMessage() {
      return this.t('文件中未检测到有效数据行（仅包含表头）。请在下载的模板中填入数据后再行导入。');
    }
  },
  watch: {
    visible(val) {
      if (val) {
        this.resetState();
      }
    }
  },
  methods: {
    close() {
      this.$emit('update:visible', false);
    },
    finishImport() {
      this.close();
      this.$emit('refresh');
    },
    resetState() {
      this.isDragOver = false;
      this.isAnalyzing = false;
      this.isCommitting = false;
      this.isPreviewMode = false;
      this.isImportCompleted = false;
      this.currentFileName = '';
      this.selectedFile = null;
      this.statusMessage = '';
      this.statusIntent = 'info';
      this.totalCount = 0;
      this.validCount = 0;
      this.invalidCount = 0;
      this.dynamicHeaders = [];
      this.previewRows = [];
      this.validRowIndexes = [];
      this.failedRowsList = [];
      this.columnWidths = {};
      this.committedSuccessCount = 0;
      this.committedFailedCount = 0;
      this.currentPage = 1;
    },
    resetToUpload() {
      this.resetState();
    },
    startColumnResize(e, colKey) {
      const th = e.target.parentElement;
      const startX = e.clientX;
      const startWidth = th.offsetWidth;
      document.body.style.cursor = 'col-resize';
      document.body.style.userSelect = 'none';

      const onMouseMove = (moveEvent) => {
        const delta = moveEvent.clientX - startX;
        const newWidth = Math.max(50, startWidth + delta);
        this.columnWidths = {
          ...this.columnWidths,
          [colKey]: `${newWidth}px`
        };
      };

      const onMouseUp = () => {
        document.removeEventListener('mousemove', onMouseMove);
        document.removeEventListener('mouseup', onMouseUp);
        document.body.style.cursor = '';
        document.body.style.userSelect = '';
      };

      document.addEventListener('mousemove', onMouseMove);
      document.addEventListener('mouseup', onMouseUp);
    },
    triggerFileInput() {
      if (this.isAnalyzing) return;
      this.$refs.fileInputRef?.click();
    },
    onDragOver(e) {
      this.isDragOver = true;
    },
    onDrop(e) {
      this.isDragOver = false;
      const files = e.dataTransfer?.files;
      if (files && files.length > 0) {
        this.processFile(files[0]);
      }
    },
    onFileChange(e) {
      const files = e.target.files;
      if (files && files.length > 0) {
        this.processFile(files[0]);
      }
      e.target.value = '';
    },
    localDownloadName(kind) {
      const name = String(this.domainName || this.entityName || 'download').replace(/[\\/:*?"<>|]/g, '_');
      return `${name}_${this.t(kind)}.xlsx`;
    },
    saveBlob(blob, fileName) {
      const downloadUrl = window.URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = downloadUrl;
      a.download = fileName;
      document.body.appendChild(a);
      a.click();
      document.body.removeChild(a);
      window.URL.revokeObjectURL(downloadUrl);
    },
    importUrl(action) {
      const url = `/api/data/${encodeURIComponent(this.entityName)}/${action}`;
      return this.viewCode ? `${url}?viewCode=${encodeURIComponent(this.viewCode)}` : url;
    },
    async downloadTemplate() {
      try {
        const url = this.importUrl('import-template');
        const res = await fetch(url, { credentials: 'include' });
        if (!res.ok) {
          const json = await res.json().catch(() => null);
          throw new Error(json?.errorMessage || this.t('下载模板失败'));
        }
        const blob = await res.blob();
        this.saveBlob(blob, fileNameFromDisposition(res.headers.get('Content-Disposition')) || this.localDownloadName('导入模板'));
      } catch (err) {
        this.statusMessage = this.t('下载模板失败: {0}', err.message);
        this.statusIntent = 'error';
      }
    },
    async processFile(file) {
      if (!file) return;
      this.selectedFile = file;
      this.currentFileName = file.name;
      this.isAnalyzing = true;
      this.statusMessage = '';

      try {
        const formData = new FormData();
        formData.append('file', file, file.name);

        const res = await fetch(this.importUrl('import-preview'), {
          method: 'POST',
          credentials: 'include',
          body: formData
        });

        const api = window.AclApi ? await window.AclApi.readApi(res) : { ok: res.ok, data: await res.json() };
        if (!api.ok) {
          throw new Error(api.message || api.errorMessage || this.t('解析文件失败'));
        }

        const data = api.data || {};
        this.totalCount = data.totalCount || data.TotalCount || 0;
        this.validCount = data.validCount || data.ValidCount || 0;
        this.invalidCount = data.invalidCount || data.InvalidCount || 0;
        this.dynamicHeaders = data.headers || data.Headers || [];

        const rawRows = data.rows || data.Rows || [];
        this.previewRows = rawRows.map(r => ({
          rowIndex: r.rowIndex || r.RowIndex,
          isValid: r.isValid !== undefined ? r.isValid : r.IsValid,
          errorReason: r.errorReason || r.ErrorReason || '',
          rowData: r.rowData || r.RowData || {}
        }));
        this.validRowIndexes = data.validRowIndexes || data.ValidRowIndexes || [];
        if (this.validRowIndexes.length === 0) {
          this.validRowIndexes = this.previewRows.filter(r => r.isValid).map(r => r.rowIndex);
        }

        this.failedRowsList = this.previewRows
          .filter(r => !r.isValid)
          .map(r => ({
            rowIndex: r.rowIndex,
            reason: r.errorReason || this.t('校验失败'),
            rowData: r.rowData
          }));

        this.currentPage = 1;
        this.isPreviewMode = true;
      } catch (err) {
        this.statusMessage = this.t('解析文件异常: {0}', err.message);
        this.statusIntent = 'error';
      } finally {
        this.isAnalyzing = false;
      }
    },
    async handleDialogConfirm() {
      if (this.isImportCompleted) {
        this.finishImport();
        return;
      }

      if (!this.selectedFile || !this.isPreviewMode) return;

      this.isCommitting = true;
      this.statusMessage = '';

      try {
        const formData = new FormData();
        formData.append('file', this.selectedFile, this.selectedFile.name);

        const validRowIndexes = (this.validRowIndexes && this.validRowIndexes.length)
          ? this.validRowIndexes
          : this.previewRows.filter(r => r.isValid).map(r => r.rowIndex);
        if (validRowIndexes.length > 0) {
          formData.append('validRowIndexes', JSON.stringify(validRowIndexes));
        }

        const res = await fetch(this.importUrl('import'), {
          method: 'POST',
          credentials: 'include',
          body: formData
        });

        const api = window.AclApi ? await window.AclApi.readApi(res) : { ok: res.ok, data: await res.json() };
        if (!api.ok) {
          throw new Error(api.message || api.errorMessage || this.t('导入入库失败'));
        }

        const data = api.data || {};
        this.committedSuccessCount = data.successCount || data.SuccessCount || 0;
        this.committedFailedCount = data.failedCount || data.FailedCount || 0;

        if (data.failedRows && Array.isArray(data.failedRows)) {
          this.failedRowsList = data.failedRows.map(r => ({
            rowIndex: r.rowIndex || r.RowIndex,
            reason: r.reason || r.Reason || this.t('导入失败'),
            rowData: r.rowData || r.RowData || {}
          }));
        }

        this.isImportCompleted = true;
      } catch (err) {
        this.statusMessage = this.t('导入入库失败: {0}', err.message);
        this.statusIntent = 'error';
      } finally {
        this.isCommitting = false;
      }
    },
    async exportFailedData() {
      if (!this.failedRowsList || this.failedRowsList.length === 0) {
        this.statusMessage = this.t('没有失败数据可供导出');
        this.statusIntent = 'warning';
        return;
      }

      try {
        const res = await fetch(`/api/data/${encodeURIComponent(this.entityName)}/export-failed`, {
          method: 'POST',
          credentials: 'include',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ failedRows: this.failedRowsList })
        });

        if (!res.ok) {
          const json = await res.json().catch(() => null);
          throw new Error(json?.errorMessage || this.t('导出失败数据失败'));
        }

        const blob = await res.blob();
        this.saveBlob(blob, fileNameFromDisposition(res.headers.get('Content-Disposition')) || this.localDownloadName('导入失败数据'));
      } catch (err) {
        this.statusMessage = this.t('导出失败数据异常: {0}', err.message);
        this.statusIntent = 'error';
      }
    }
  }
};
</script>

<style scoped>
.acl-import-container {
  display: flex;
  flex-direction: column;
  background: var(--acl-color-bg-card, #ffffff);
  box-sizing: border-box;
  font-family: var(--acl-font-family, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif);
  padding: 0;
  overflow: hidden;
}

/* 1. Header */
.acl-import-header {
  height: 42px;
  padding: 0 18px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  border-bottom: 1px solid var(--acl-color-border-light, #e2e8f0);
  background: var(--acl-color-bg-page, #f8fafc);
  flex-shrink: 0;
}

.acl-import-header-title {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 13px;
  font-weight: 600;
  color: var(--acl-color-text-primary, #0f172a);
}

.acl-import-title-icon {
  color: var(--acl-color-primary, #0078d4);
  font-size: 16px;
}

.acl-import-close-btn {
  min-width: 28px !important;
  height: 28px !important;
  padding: 0 !important;
  border: none !important;
  outline: none !important;
  box-shadow: none !important;
  display: inline-flex !important;
  align-items: center !important;
  justify-content: center !important;
  border-radius: 4px !important;
}

.acl-import-close-btn:hover {
  background-color: rgba(0, 0, 0, 0.06) !important;
}

.acl-status-banner {
  margin: 12px 18px 0 18px;
  padding: 8px 12px;
  border-radius: 4px;
  font-size: 12px;
  display: flex;
  align-items: center;
  gap: 8px;
  flex-shrink: 0;
}

.acl-status-banner.is-error {
  background-color: var(--acl-color-danger-bg, #fff2f0);
  color: var(--acl-color-danger-text, #ff4d4f);
  border: 1px solid var(--acl-color-danger-border, #ffccc7);
}

.acl-status-banner.is-warning {
  background-color: var(--acl-color-warning-bg, #fffbe6);
  color: var(--acl-color-warning-text, #faad14);
  border: 1px solid var(--acl-color-warning-border, #ffe58f);
}

.acl-status-banner.is-info {
  background-color: var(--acl-color-info-bg, #e6f7ff);
  color: var(--acl-color-info-text, #1890ff);
  border: 1px solid var(--acl-color-info-border, #91d5ff);
}

/* 2. Step 1: Upload (紧凑雅致) */
.import-step-upload {
  padding: 16px 20px;
  display: flex;
  flex-direction: column;
  gap: 14px;
}

.import-section {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-shrink: 0;
}

.import-hint {
  font-size: 12px;
  color: var(--acl-color-text-secondary, #64748b);
}

.dropzone-container {
  display: flex;
  flex-direction: column;
}

.acl-dropzone {
  border: 2px dashed var(--acl-color-border, #cbd5e1);
  border-radius: 8px;
  display: flex;
  align-items: center;
  justify-content: center;
  background-color: var(--acl-color-bg-page, #f8fafc);
  cursor: pointer;
  transition: all 0.2s ease;
  user-select: none;
  padding: 36px 20px;
  min-height: 200px;
  box-sizing: border-box;
}

.acl-dropzone:hover {
  border-color: var(--acl-color-primary, #0078d4);
  background-color: #f0f7ff;
}

.acl-dropzone.is-dragover {
  border-color: var(--acl-color-primary, #0078d4);
  background-color: var(--acl-color-info-bg, #e6f7ff);
  transform: scale(0.99);
}

.acl-dropzone.is-disabled {
  cursor: not-allowed;
  opacity: 0.8;
}

.acl-dropzone-content {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 8px;
  text-align: center;
}

.acl-dropzone-icon {
  font-size: 44px;
  color: var(--acl-color-primary, #0078d4);
}

.acl-dropzone-primary {
  font-size: 14px;
  font-weight: 600;
  color: var(--acl-color-text-primary, #1e293b);
}

.acl-dropzone-secondary {
  font-size: 12px;
  color: var(--acl-color-text-secondary, #64748b);
}

.analyzing-overlay {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 12px;
}

.analyzing-text {
  font-size: 13px;
  color: #444444;
}

/* 3. Step 2: Preview (电子表格) */
.import-step-preview {
  padding: 12px 18px;
  display: flex;
  flex-direction: column;
  gap: 8px;
  height: 440px;
  box-sizing: border-box;
  overflow: hidden;
}

.preview-header-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 6px 12px;
  background: var(--acl-color-bg-page, #f8fafc);
  border: 1px solid var(--acl-color-border-light, #e2e8f0);
  border-radius: 4px;
  font-size: 12px;
  flex-shrink: 0;
}

.preview-summary {
  display: flex;
  align-items: center;
  gap: 12px;
}

.file-name-pill {
  background: var(--acl-color-bg-card, #ffffff);
  border: 1px solid var(--acl-color-border, #cbd5e1);
  padding: 2px 10px;
  border-radius: 12px;
  font-weight: 500;
  color: var(--acl-color-text-primary, #1e293b);
  max-width: 240px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.stat-valid {
  color: var(--acl-color-success-text, #107c41);
  font-weight: 600;
}

.stat-invalid {
  color: var(--acl-color-danger-text, #d13438);
  font-weight: 600;
}

.stat-muted {
  color: var(--acl-color-text-secondary, #64748b);
  font-weight: 500;
}

.preview-header-actions {
  display: flex;
  align-items: center;
  gap: 6px;
}

/* 预览表格容器 (全弹窗唯一内部滚动区) */
.failed-table-wrapper {
  flex: 1;
  min-height: 0;
  overflow: auto;
  border: 1px solid var(--acl-color-border-light, #e2e8f0);
  border-radius: 4px;
  background: var(--acl-color-bg-card, #ffffff);
  position: relative;
}

.acl-failed-preview-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 12px;
  text-align: left;
  white-space: nowrap;
  table-layout: fixed;
}

.acl-failed-preview-table thead {
  position: sticky;
  top: 0;
  z-index: 3;
  background: var(--acl-color-bg-page, #f8fafc);
}

.acl-failed-preview-table th {
  position: relative;
  padding: 8px 12px;
  font-weight: 600;
  color: var(--acl-color-text-primary, #334155);
  border-bottom: 1px solid var(--acl-color-border-light, #e2e8f0);
  border-right: 1px solid var(--acl-color-bg-hover, #f1f5f9);
  background: var(--acl-color-bg-page, #f8fafc);
  user-select: none;
  overflow: hidden;
  text-overflow: ellipsis;
  box-sizing: border-box;
}

/* 鼠标拖拽调整列宽手柄 */
.col-resizer {
  position: absolute;
  top: 0;
  right: 0;
  width: 6px;
  bottom: 0;
  cursor: col-resize;
  user-select: none;
  z-index: 10;
  transition: background 0.15s ease;
}

.col-resizer:hover,
.col-resizer:active {
  background: var(--acl-color-primary, #0078d4);
  opacity: 0.7;
}

.acl-failed-preview-table th.col-status {
  text-align: center;
}

.acl-failed-preview-table th.col-index {
  text-align: center;
}

.acl-failed-preview-table td {
  padding: 6px 12px;
  color: var(--acl-color-text-primary, #334155);
  border-bottom: 1px solid var(--acl-color-bg-hover, #f1f5f9);
  border-right: 1px solid var(--acl-color-bg-page, #f8fafc);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.acl-failed-preview-table td.col-status {
  text-align: center;
}

.acl-failed-preview-table td.col-index {
  text-align: center;
  color: var(--acl-color-text-secondary, #64748b);
  font-weight: 500;
}

.acl-failed-preview-table td.col-reason {
  font-weight: 500;
}

.row-invalid td.col-reason {
  color: var(--acl-color-danger-text, #d13438);
}

.row-valid td.col-reason {
  color: var(--acl-color-success-text, #107c41);
  text-align: center;
}

.row-invalid {
  background: #fff8f8;
}

.row-invalid:hover {
  background: #fee2e2 !important;
}

.acl-failed-preview-table tbody tr:hover {
  background: #f0f7ff;
}

.empty-table-cell {
  text-align: center !important;
  color: var(--acl-color-text-secondary, #64748b);
  padding: 36px 16px !important;
  font-size: 12px;
  background: var(--acl-color-bg-card, #ffffff) !important;
}

/* Status Badges */
.tag-badge {
  display: inline-block;
  padding: 1px 7px;
  border-radius: 3px;
  font-size: 11px;
  font-weight: 600;
}

.tag-valid {
  background: #e6f4ea;
  color: #137333;
  border: 1px solid #ceead6;
}

.tag-invalid {
  background: #fce8e6;
  color: #c5221f;
  border: 1px solid #fad2cf;
}

/* Pagination Bar */
.preview-pagination-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 5px 12px;
  background: var(--acl-color-bg-page, #f8fafc);
  border: 1px solid var(--acl-color-border-light, #e2e8f0);
  border-radius: 4px;
  font-size: 12px;
  flex-shrink: 0;
}

.pagination-info {
  color: var(--acl-color-text-secondary, #64748b);
  font-size: 12px;
}

.pagination-actions {
  display: flex;
  align-items: center;
  gap: 8px;
}

.acl-page-size-select {
  height: 24px;
  padding: 0 4px;
  font-size: 12px;
  border: 1px solid var(--acl-color-border, #cbd5e1);
  border-radius: 4px;
  background-color: var(--acl-color-bg-card, #ffffff);
  color: var(--acl-color-text-primary, #334155);
  outline: none;
  cursor: pointer;
}

.pagination-page-text {
  font-weight: 600;
  color: var(--acl-color-text-primary, #1e293b);
  min-width: 36px;
  text-align: center;
  font-size: 12px;
}

/* 4. Step 3: Complete */
.complete-container {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  padding: 36px 20px;
  text-align: center;
}

.complete-success-icon {
  font-size: 52px;
  color: var(--acl-color-success-text, #107c41);
}

.complete-title {
  font-size: 16px;
  font-weight: 600;
  color: var(--acl-color-text-primary, #1e293b);
  margin-top: 12px;
  margin-bottom: 0;
}

.complete-desc {
  font-size: 13px;
  color: var(--acl-color-text-secondary, #64748b);
  margin-top: 6px;
}

/* 5. Footer Bar */
.acl-import-footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 10px 18px;
  border-top: 1px solid var(--acl-color-border-light, #e2e8f0);
  background: var(--acl-color-bg-page, #f8fafc);
  flex-shrink: 0;
}

.acl-footer-left {
  display: flex;
  align-items: center;
  gap: 8px;
}

.acl-footer-actions {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-left: auto;
}

.acl-export-failed-btn {
  color: var(--acl-color-danger-text, #d13438) !important;
}
</style>
