<template>
  <AclDialog
    :visible="open"
    title="上传附件"
    subtitle="文件归到指定宿主单据"
    icon="fluent:arrow-upload-24-regular"
    width="520px"
    confirm-text="完成"
    @close="close"
    @confirm="close">
    <div class="acl-upload-attachment">
      <label class="acl-upload-attachment__label">宿主实体</label>
      <fluent-text-input
        :value="formOwnerType"
        placeholder="例如 MItem"
        style="width: 100%;"
        @input="e => formOwnerType = e.target.value">
      </fluent-text-input>

      <label class="acl-upload-attachment__label">宿主 Id</label>
      <fluent-text-input
        :value="formOwnerId"
        placeholder="单据主键"
        style="width: 100%;"
        @input="e => formOwnerId = e.target.value">
      </fluent-text-input>

      <AclAttachments
        :owner-type="boundType"
        :owner-id="boundId"
        @changed="onUploaded?.()" />
    </div>
  </AclDialog>
</template>

<script>
import AclDialog from '/_content/ACLPlugins.Core/vue-components/AclDialog.vue';
import AclAttachments from '/_content/ACLPlugins.Core/vue-components/views/components/AclAttachments.vue';

export default {
  name: 'UploadAttachmentDialog',
  components: { AclDialog, AclAttachments },
  props: {
    ownerType: { type: String, default: '' },
    ownerId: { type: String, default: '' },
    onUploaded: { type: Function, default: null },
    onRequestClose: { type: Function, default: null }
  },
  data() {
    return {
      open: true,
      formOwnerType: this.ownerType || '',
      formOwnerId: this.ownerId && this.ownerId !== '0' ? String(this.ownerId) : '',
      boundType: '',
      boundId: '',
      bindTimer: null
    };
  },
  computed: {
    normalizedType() {
      const value = (this.formOwnerType || '').trim();
      return /^[A-Za-z][A-Za-z0-9]{0,63}$/.test(value) ? value : '';
    },
    normalizedId() {
      const value = (this.formOwnerId || '').trim();
      return /^[1-9]\d*$/.test(value) ? value : '';
    }
  },
  mounted() {
    this.applyBound();
  },
  beforeUnmount() {
    clearTimeout(this.bindTimer);
  },
  watch: {
    formOwnerType() { this.scheduleBind(); },
    formOwnerId() { this.scheduleBind(); }
  },
  methods: {
    applyBound() {
      this.boundType = this.normalizedType;
      this.boundId = this.normalizedId;
    },
    scheduleBind() {
      clearTimeout(this.bindTimer);
      this.bindTimer = setTimeout(() => this.applyBound(), 400);
    },
    close() {
      this.open = false;
      this.onRequestClose?.();
    }
  }
};
</script>

<style>
.acl-upload-attachment {
  display: flex;
  flex-direction: column;
  gap: var(--acl-gap-sm, 6px);
  font-family: var(--acl-font-family);
  color: var(--acl-color-text-primary);
  font-size: var(--acl-font-size-base);
}
.acl-upload-attachment__label {
  margin-top: var(--acl-gap-sm, 6px);
  font-size: var(--acl-font-size-sm, 12px);
  font-weight: 500;
}
</style>
