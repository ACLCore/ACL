// 弹层与下拉面板的视口定位计算，避免被弹窗或表格的 overflow 裁切。
export function computeFloatingOverlayRect(anchorRect, panelSize, viewport, options = {}) {
  const gap = options.gap ?? 4;
  const margin = options.margin ?? 8;
  const minWidth = options.minWidth ?? 0;
  const maxWidth = options.maxWidth ?? 520;
  const availWidth = Math.max(160, viewport.width - margin * 2);

  const width = minWidth > 0
    ? Math.min(Math.max(anchorRect.width, minWidth), maxWidth, availWidth)
    : Math.min(Math.max(panelSize.width || anchorRect.width, anchorRect.width), maxWidth, availWidth);

  let left = anchorRect.left;
  if (options.boundaryRect) {
    const bLeft = options.boundaryRect.left + margin;
    const bRight = options.boundaryRect.right - margin;
    if (left + width > bRight && anchorRect.right - width >= bLeft) {
      left = anchorRect.right - width;
    }
  }

  if (left + width > viewport.width - margin) {
    left = anchorRect.right - width >= margin
      ? anchorRect.right - width
      : viewport.width - margin - width;
  }
  left = Math.max(margin, left);

  const panelHeight = panelSize.height || 240;
  const spaceBelow = viewport.height - margin - (anchorRect.bottom + gap);
  const spaceAbove = anchorRect.top - gap - margin;

  let placement = 'bottom';
  let top = anchorRect.bottom + gap;
  let maxHeight = Math.max(140, spaceBelow);

  if (panelHeight > spaceBelow && spaceAbove > spaceBelow) {
    placement = 'top';
    maxHeight = Math.max(140, spaceAbove);
    top = Math.max(margin, anchorRect.top - gap - Math.min(panelHeight, maxHeight));
  } else {
    top = Math.max(margin, top);
  }

  return { left, top, width, maxHeight, placement };
}

export function createFloatingOverlayMixin({ minWidth = 0, maxWidth = 520 } = {}) {
  return {
    props: {
      anchorEl: { default: null }
    },
    data: () => ({
      overlayStyle: { visibility: 'hidden' }
    }),
    watch: {
      visible: {
        immediate: true,
        handler(val) {
          if (val) {
            this.overlayStyle = { visibility: 'hidden' };
            this.$nextTick(() => {
              this.attachFloatingOverlay();
              this.updateFloatingPosition();
            });
          } else {
            this.detachFloatingOverlay();
          }
        }
      },
      items() {
        if (this.visible) {
          this.$nextTick(() => this.updateFloatingPosition());
        }
      }
    },
    beforeUnmount() {
      this.detachFloatingOverlay();
    },
    methods: {
      resolveAnchorElement() {
        const raw = typeof this.anchorEl === 'function' ? this.anchorEl() : this.anchorEl;
        return raw?.$el || raw || null;
      },
      updateFloatingPosition() {
        const anchor = this.resolveAnchorElement();
        const panel = this.$refs.overlay;
        if (!anchor || !panel || typeof anchor.getBoundingClientRect !== 'function' || typeof window === 'undefined') {
          return;
        }
        const anchorRect = anchor.getBoundingClientRect();
        const dialogPanel = typeof anchor.closest === 'function' ? anchor.closest('.acl-dialog-panel') : null;
        const boundaryRect = dialogPanel ? dialogPanel.getBoundingClientRect() : null;
        const rect = computeFloatingOverlayRect(
          anchorRect,
          { width: panel.offsetWidth, height: panel.offsetHeight },
          { width: window.innerWidth, height: window.innerHeight },
          { minWidth, maxWidth, boundaryRect }
        );
        const nextStyle = {
          left: `${Math.round(rect.left)}px`,
          top: `${Math.round(rect.top)}px`,
          maxHeight: `${Math.round(rect.maxHeight)}px`,
          visibility: 'visible'
        };
        if (minWidth > 0) {
          nextStyle.width = `${Math.round(rect.width)}px`;
        }
        this.overlayStyle = nextStyle;
      },
      attachFloatingOverlay() {
        this.detachFloatingOverlay();
        if (typeof window === 'undefined' || typeof document === 'undefined') return;

        this._onFloatingReposition = () => {
          if (this.visible) this.updateFloatingPosition();
        };
        this._onFloatingPointerDown = (event) => {
          if (!this.visible) return;
          const panel = this.$refs.overlay;
          const anchor = this.resolveAnchorElement();
          const path = typeof event.composedPath === 'function' ? event.composedPath() : [];
          const inPanel = panel && (path.includes(panel) || panel.contains(event.target));
          const inAnchor = anchor && (path.includes(anchor) || anchor.contains(event.target));
          if (!inPanel && !inAnchor) {
            this.close?.();
          }
        };

        window.addEventListener('resize', this._onFloatingReposition);
        window.addEventListener('scroll', this._onFloatingReposition, true);
        document.addEventListener('mousedown', this._onFloatingPointerDown, true);

        if (typeof ResizeObserver !== 'undefined' && this.$refs.overlay) {
          this._floatingResizeObserver = new ResizeObserver(() => this._onFloatingReposition?.());
          this._floatingResizeObserver.observe(this.$refs.overlay);
        }
      },
      detachFloatingOverlay() {
        if (typeof window !== 'undefined' && this._onFloatingReposition) {
          window.removeEventListener('resize', this._onFloatingReposition);
          window.removeEventListener('scroll', this._onFloatingReposition, true);
        }
        if (typeof document !== 'undefined' && this._onFloatingPointerDown) {
          document.removeEventListener('mousedown', this._onFloatingPointerDown, true);
        }
        this._floatingResizeObserver?.disconnect();
        this._floatingResizeObserver = null;
        this._onFloatingReposition = null;
        this._onFloatingPointerDown = null;
      }
    }
  };
}
