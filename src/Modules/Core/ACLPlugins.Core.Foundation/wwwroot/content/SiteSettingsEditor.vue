<template>
  <div class="acl-site-settings">
    <div class="acl-site-settings__header">
      <span class="acl-site-settings__title">{{ title || '系统设置' }}</span>
      <fluent-button v-if="canManage" appearance="primary" :disabled="saving || !loaded" @click="!(saving || !loaded) && (save($event))">保存</fluent-button>
    </div>
    <p v-if="error" class="acl-site-settings__error">{{ error }}</p>
    <div :inert="!canManage || saving">
    <EntityFormBody
      v-if="loaded"
      v-model="form"
      :ui-config="uiConfig"
      :entity-name="'SiteSettings.' + sectionName"
      :field-errors="fieldErrors"
      :is-new="false" />
    </div>
  </div>
</template>

<script>
import { registerPendingChanges } from '/_content/ACLPlugins.Core/vue-components/helpers/pendingChanges.js';
import EntityFormBody from '/_content/ACLPlugins.Core/vue-components/views/EntityFormBody.vue';
import { contentGet, contentSend } from '/_content/ACLPlugins.Core.Foundation/content/contentApi.js';

export default {
  name: 'SiteSettingsEditor',
  components: { EntityFormBody },
  props: {
    sectionName: { type: String, required: true },
    title: { type: String, default: '' },
    canManage: { type: Boolean, default: false }
  },
  data() {
    return { uiConfig: null, form: {}, loaded: false, saving: false, error: '', fieldErrors: {}, savedForm: '{}' };
  },
  mounted() {
    this.unregisterPending = registerPendingChanges({
      element: this.$el,
      hasChanges: () => this.canManage && this.loaded && JSON.stringify(this.form) !== this.savedForm,
      isSaving: () => this.saving,
      discard: () => { this.form = JSON.parse(this.savedForm); }
    });
    this.load();
  },
  beforeUnmount() { this.unregisterPending?.(); },
  methods: {
    path() {
      return '/api/site-settings/' + encodeURIComponent(this.sectionName);
    },
    async load() {
      this.error = '';
      try {
        const data = await contentGet(this.path());
        this.uiConfig = data.ui.uiConfig;
        this.form = { ...data.form };
        this.savedForm = JSON.stringify(this.form);
        this.loaded = true;
      } catch (err) {
        this.error = err.message || '读取失败';
      }
    },
    async save() {
      if (!this.canManage || this.saving || !this.loaded) return;
      this.saving = true;
      this.error = '';
      this.fieldErrors = {};
      try {
        await contentSend(this.path(), 'PUT', { form: this.form });
        this.$toast?.success('已保存');
        await this.load();
      } catch (err) {
        const errors = err.data && (err.data.fieldErrors || err.data.FieldErrors);
        if (errors && typeof errors === 'object') this.fieldErrors = errors;
        this.error = err.message || '保存失败';
        this.$toast?.error(this.error);
      } finally {
        this.saving = false;
      }
    }
  }
};
</script>

<style>
.acl-site-settings {
  height: 100%;
  display: flex;
  flex-direction: column;
  gap: 10px;
  min-height: 0;
  overflow: auto;
  color: var(--acl-color-text-primary);
  font-family: var(--acl-font-family);
  font-size: var(--acl-font-size-base, 12px);
}
.acl-site-settings__header { display: flex; align-items: center; justify-content: space-between; padding-bottom: 6px; border-bottom: 1px solid var(--acl-color-border); }
.acl-site-settings__title { font-size: 14px; font-weight: 600; }
.acl-site-settings__error { color: var(--acl-color-danger-text); margin: 0; }
</style>
