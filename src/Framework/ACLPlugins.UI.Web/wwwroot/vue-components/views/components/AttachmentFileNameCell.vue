<template>
  <button type="button" class="acl-attachment-file" :title="name" @click.stop="open">{{ name }}</button>
</template>

<script>
import { openAttachmentPreview } from './attachmentPreview.js';

export default {
  name: 'AttachmentFileNameCell',
  props: {
    row: { type: Object, required: true },
    col: { type: Object, default: () => ({}) },
    mode: { type: String, default: 'display' }
  },
  computed: {
    name() {
      return this.row?.fileName || this.row?.FileName || '';
    }
  },
  methods: {
    open() {
      openAttachmentPreview(this.row);
    }
  }
};
</script>

<style scoped>
.acl-attachment-file {
  display: block;
  width: 100%;
  padding: 0;
  border: 0;
  background: transparent;
  text-align: left;
  color: var(--acl-color-primary);
  font: inherit;
  font-size: var(--acl-font-size-base);
  cursor: pointer;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.acl-attachment-file:hover {
  text-decoration: underline;
}
</style>
