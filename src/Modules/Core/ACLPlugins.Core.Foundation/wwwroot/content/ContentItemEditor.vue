<template>
  <AclDialog
    :visible="open"
    :dialog-id="dialogId"
    :title="title"
    :subtitle="contentType"
    icon="fluent:form-24-regular"
    width="760px"
    confirm-text="保存"
    :confirm-loading="saving"
    :confirm-disabled="!canSave"
    @close="close"
    @confirm="save">
    <div class="acl-content-editor" :inert="saving">
      <div v-if="!hasDynamicCode || !hasDynamicName" class="acl-content-editor__meta">
        <label v-if="!hasDynamicCode">编码
          <fluent-text-input :value="code" :readonly="!isNew" placeholder="如 MFG" style="width: 100%;" @input="onKey"></fluent-text-input>
        </label>
        <label v-if="!hasDynamicName">名称
          <fluent-text-input :value="name" placeholder="如 制造商" style="width: 100%;" @input="e => name = e.target.value"></fluent-text-input>
        </label>
        <label v-if="!isNew">组织（由登录会话决定，* 为全局）
          <fluent-text-input :value="orgId" readonly style="width: 100%;"></fluent-text-input>
        </label>
      </div>
      <EntityFormBody
        v-if="detailProperties.length"
        v-model="form"
        :ui-config="formConfig"
        :entity-name="entityName"
        :field-errors="fieldErrors"
        :is-new="isNew" />
      <p v-else class="acl-content-editor__empty">这个类型还没有可编辑的字段。</p>
    </div>
  </AclDialog>
</template>

<script>
import { registerPendingChanges, confirmLeave } from '/_content/ACLPlugins.Core/vue-components/helpers/pendingChanges.js';
import AclDialog from '/_content/ACLPlugins.Core/vue-components/AclDialog.vue';
import EntityFormBody from '/_content/ACLPlugins.Core/vue-components/views/EntityFormBody.vue';
import { contentSend } from '/_content/ACLPlugins.Core.Foundation/content/contentApi.js';
import { isBuiltinField } from '/_content/ACLPlugins.Core.Foundation/content/contentFields.js';

export default {
  name: 'ContentItemEditor',
  components: { AclDialog, EntityFormBody },
  props: {
    canSave: { type: Boolean, default: false },
    contentType: { type: String, required: true },
    domainName: { type: String, default: '' },
    uiConfig: { type: Object, default: () => ({}) },
    item: { type: Object, default: null }
  },
  emits: ['close', 'saved'],
  data() {
    const item = this.item || {};
    const form = { ...(item.form || item.Form || {}) };
    const isNew = !item.code && !item.Code;
    const cfg = this.uiConfig || {};
    const props = cfg.detailProperties || cfg.DetailProperties || [];
    for (const prop of props) {
      const name = prop.propertyName || prop.PropertyName;
      const fallback = prop.defaultValue !== undefined ? prop.defaultValue : prop.DefaultValue;
      if (name && form[name] === undefined && fallback !== undefined && fallback !== null) form[name] = fallback;
      if (name && isBuiltinField(this.contentType, name, 'code')) {
        if (!form[name]) form[name] = item.code || item.Code || '';
      }
      if (name && isBuiltinField(this.contentType, name, 'name')) {
        if (!form[name]) form[name] = item.name || item.Name || '';
      }
    }
    return {
      open: true,
      saving: false,
      dialogId: `content-item-${Date.now()}`,
      isNew,
      code: item.code || item.Code || '',
      name: item.name || item.Name || '',
      orgId: item.orgId || item.OrgId || '',
      enterpriseId: item.enterpriseId || item.EnterpriseId || '',
      etag: item.etag || item.ETag || '',
      form,
      fieldErrors: {}
    };
  },
  mounted() {
    this.savedSnapshot = this.snapshot();
    this.unregisterPending = registerPendingChanges({ element: this.$el,
      hasChanges: () => this.snapshot() !== this.savedSnapshot,
      isSaving: () => this.saving,
      discard: () => { this.savedSnapshot = this.snapshot(); this.open = false; this.$emit('close'); } });
  },
  beforeUnmount() { this.unregisterPending?.(); },
  computed: {
    title() {
      const name = this.domainName || this.contentType;
      return (this.isNew ? '新建 ' : '编辑 ') + name;
    },
    entityName() {
      return (this.uiConfig && (this.uiConfig.entityName || this.uiConfig.EntityName)) || ('Content.' + this.contentType);
    },
    detailProperties() {
      const cfg = this.uiConfig || {};
      return cfg.detailProperties || cfg.DetailProperties || [];
    },
    hasDynamicCode() {
      return this.detailProperties.some(p => isBuiltinField(this.contentType, p.propertyName || p.PropertyName, 'code'));
    },
    hasDynamicName() {
      return this.detailProperties.some(p => isBuiltinField(this.contentType, p.propertyName || p.PropertyName, 'name'));
    },
    formConfig() {
      return {
        ...(this.uiConfig || {}),
        domainName: this.domainName || this.contentType,
        detailProperties: this.detailProperties
      };
    }
  },
  methods: {
    onKey(e) {
      this.code = e.target.value;
    },
    snapshot() { return JSON.stringify({ code: this.code, name: this.name, form: this.form }); },
    async close() {
      if (!await confirmLeave(this.$el)) return;
      this.open = false;
      this.$emit('close');
    },
    async save() {
      if (!this.canSave || this.saving) return;
      this.saving = true;
      this.fieldErrors = {};
      let submitCode = this.code;
      let submitName = this.name;
      for (const key of Object.keys(this.form)) {
        if (isBuiltinField(this.contentType, key, 'code')) {
          if (this.form[key]) submitCode = String(this.form[key]).trim();
        } else if (isBuiltinField(this.contentType, key, 'name')) {
          if (this.form[key] != null) submitName = String(this.form[key]).trim();
        }
      }
      const body = {
        contentType: this.contentType,
        code: submitCode,
        name: submitName,
        etag: this.etag,
        form: this.form
      };
      try {
        const query = this.isNew
          ? new URLSearchParams({ contentType: this.contentType })
          : new URLSearchParams({ contentType: this.contentType, itemKey: submitCode });
        const path = `/api/content/items?` + query.toString();
        await contentSend(path, this.isNew ? 'POST' : 'PUT', body);
        this.$toast?.success('已保存');
        this.savedSnapshot = this.snapshot();
        this.$emit('saved');
        this.open = false;
        this.$emit('close');
      } catch (err) {
        const errors = err.data && (err.data.fieldErrors || err.data.FieldErrors);
        if (errors && typeof errors === 'object') this.fieldErrors = errors;
        this.$toast?.error(err.message || '保存失败');
      } finally {
        this.saving = false;
      }
    }
  }
};
</script>

<style>
.acl-content-editor { display: flex; flex-direction: column; gap: var(--acl-gap-lg, 12px); }
.acl-content-editor__meta { display: grid; grid-template-columns: 1fr 1fr 1fr; gap: var(--acl-form-col-gap, 12px); }
.acl-content-editor__meta label { display: flex; flex-direction: column; gap: 4px; font-size: var(--acl-font-size-sm, 12px); }
.acl-content-editor__empty { margin: 0; color: var(--acl-color-text-muted); }
</style>
