<template>
  <div
    class="acl-resizer"
    :class="{ 'is-dragging': isDragging }"
    title="上下拖动调节主从表格高度比例">
    <div class="acl-resizer-line"></div>
  </div>
</template>

<script>
export default {
  name: 'PageResizer',
  emits: ['update-height'],
  data() {
    return {
      isDragging: false
    };
  },
  mounted() {
    if (window.AclResizer && this.$el) {
      window.AclResizer.init(this.$el, null, {
        direction: 'row',
        applyFlex: false,
        onDrag: (pct) => {
          this.isDragging = true;
          this.$emit('update-height', pct);
        },
        onResizeEnd: (pct) => {
          this.isDragging = false;
          this.$emit('update-height', pct);
        }
      });
    }
  },
  beforeUnmount() {
    if (window.AclResizer && this.$el) {
      window.AclResizer.destroy(this.$el);
    }
  }
}
</script>
