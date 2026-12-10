<template>
  <div 
    class="acl-col-resizer" 
    :class="{ 'is-dragging': isDragging }"
    @mousedown="startDrag">
    <div class="acl-col-resizer-line"></div>
  </div>
</template>

<script>
export default {
  name: 'PageColumnResizer',
  emits: ['update-width'],
  data() {
    return {
      isDragging: false,
      startX: 0,
      startWidth: 0,
      parentWidth: 0,
      nextWidth: 0
    };
  },
  methods: {
    startDrag(e) {
      this.isDragging = true;
      this.startX = e.clientX;

      const prevEl = this.$el.previousElementSibling;
      const parentEl = this.$el.parentElement;
      const nextEl = this.$el.nextElementSibling;

      this.startWidth = prevEl ? prevEl.getBoundingClientRect().width : 0;
      this.parentWidth = parentEl ? parentEl.getBoundingClientRect().width : 0;
      this.nextWidth = nextEl ? nextEl.getBoundingClientRect().width : 0;

      document.addEventListener('mousemove', this.onDrag);
      document.addEventListener('mouseup', this.stopDrag);
      document.body.style.userSelect = 'none';
      document.body.style.cursor = 'col-resize';
    },
    onDrag(e) {
      if (!this.isDragging) return;
      if (!this.parentWidth || !this.startWidth) {
        // 回退到默认宽度计算
        const parentEl = this.$el.parentElement;
        if (!parentEl) return;
        const prevEl = this.$el.previousElementSibling;
        const prevLeft = prevEl ? prevEl.getBoundingClientRect().left : parentEl.getBoundingClientRect().left;
        const rect = parentEl.getBoundingClientRect();
        let pct = ((e.clientX - prevLeft) / rect.width) * 100;
        if (pct < 15) pct = 15;
        if (pct > 85) pct = 85;
        this.$emit('update-width', pct);
        return;
      }

      const deltaX = e.clientX - this.startX;
      let newWidth = this.startWidth + deltaX;

      const totalShared = this.nextWidth > 0 
        ? (this.startWidth + this.nextWidth)
        : (this.parentWidth * 0.85);

      const minPrev = Math.min(100, totalShared * 0.15);
      const minNext = Math.min(100, totalShared * 0.15);
      const maxWidth = totalShared - minNext;

      if (newWidth < minPrev) newWidth = minPrev;
      if (newWidth > maxWidth) newWidth = maxWidth;

      const pct = (newWidth / this.parentWidth) * 100;
      this.$emit('update-width', pct);
    },
    stopDrag() {
      if (!this.isDragging) return;
      this.isDragging = false;
      document.removeEventListener('mousemove', this.onDrag);
      document.removeEventListener('mouseup', this.stopDrag);
      document.body.style.userSelect = '';
      document.body.style.cursor = '';
    }
  },
  beforeUnmount() {
    this.stopDrag();
  }
}
</script>

<style scoped>
.acl-col-resizer {
  position: relative;
  width: 6px;
  cursor: col-resize;
  display: flex;
  justify-content: center;
  background-color: transparent;
  user-select: none;
  flex-shrink: 0;
  margin: 0;
  z-index: 2;
}

/* 隐形扩大鼠标抓取触发区（左右各外扩 3px，全线 12px 灵敏抓取） */
.acl-col-resizer::before {
  content: '';
  position: absolute;
  left: -3px;
  right: -3px;
  top: 0;
  bottom: 0;
  z-index: 1;
}

/* 纯粹极简的垂直贯穿导轨分割线 */
.acl-col-resizer-line {
  width: 1px;
  height: 100%;
  background-color: var(--acl-color-border-light, #e2e8f0);
  transition: background-color 0.18s ease, width 0.18s ease, box-shadow 0.18s ease;
}

/* 悬停与拖拽中状态：整条垂直线高亮变为主色，提供清晰全线可拖拽反馈 */
.acl-col-resizer:hover .acl-col-resizer-line,
.acl-col-resizer.is-dragging .acl-col-resizer-line {
  width: 2px;
  background-color: var(--acl-color-primary, #0078d4);
  box-shadow: 0 0 4px rgba(0, 120, 212, 0.25);
}
</style>
