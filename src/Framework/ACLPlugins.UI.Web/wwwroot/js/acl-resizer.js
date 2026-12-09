/**
 * ACLPlugins Unified Splitter / Resizer Engine
 * 统一双向导轨拖拽算法，供 Vue PageResizer 使用
 */
(function () {
  window.AclResizer = window.AclResizer || {
    init: function (resizerEl, dotNetRef, options) {
      if (!resizerEl) return;
      this.destroy(resizerEl);

      options = options || {};
      const direction = options.direction || 'row';
      const applyFlex = options.applyFlex !== false;

      let isDragging = false;
      let startPos = 0;
      let startSize = 0;
      let parentSize = 0;
      let nextSize = 0;
      let currentPct = 50;

      const onMouseDown = function (e) {
        if (e.button !== 0) return;
        e.preventDefault();

        const prevEl = resizerEl.previousElementSibling;
        const parentEl = resizerEl.parentElement;
        const nextEl = resizerEl.nextElementSibling;
        if (!prevEl || !parentEl) return;

        isDragging = true;
        resizerEl.classList.add('is-dragging');
        document.body.style.userSelect = 'none';
        document.body.style.cursor = direction === 'col' ? 'col-resize' : 'row-resize';

        if (direction === 'col') {
          startPos = e.clientX;
          startSize = prevEl.getBoundingClientRect().width;
          parentSize = parentEl.getBoundingClientRect().width;
          nextSize = nextEl ? nextEl.getBoundingClientRect().width : 0;
        } else {
          startPos = e.clientY;
          startSize = prevEl.getBoundingClientRect().height;
          parentSize = parentEl.getBoundingClientRect().height;
          nextSize = nextEl ? nextEl.getBoundingClientRect().height : 0;
        }

        document.addEventListener('mousemove', onMouseMove);
        document.addEventListener('mouseup', onMouseUp);
      };

      const onMouseMove = function (ev) {
        if (!isDragging || !parentSize) return;
        const delta = (direction === 'col' ? ev.clientX : ev.clientY) - startPos;
        let newSize = startSize + delta;

        const totalShared = nextSize > 0 ? (startSize + nextSize) : (parentSize * 0.85);
        const minPrev = Math.min(100, totalShared * 0.15);
        const minNext = Math.min(100, totalShared * 0.15);
        const maxSize = totalShared - minNext;

        if (newSize < minPrev) newSize = minPrev;
        if (newSize > maxSize) newSize = maxSize;

        currentPct = Math.round((newSize / parentSize) * 1000) / 10;
        if (applyFlex) {
          const prevEl = resizerEl.previousElementSibling;
          if (prevEl) {
            prevEl.style.flex = '0 0 ' + currentPct + '%';
          }
        }

        if (options.onDrag) {
          options.onDrag(currentPct);
        }

        window.dispatchEvent(new Event('resize'));
      };

      const onMouseUp = function () {
        if (!isDragging) return;
        isDragging = false;
        resizerEl.classList.remove('is-dragging');
        document.body.style.userSelect = '';
        document.body.style.cursor = '';

        document.removeEventListener('mousemove', onMouseMove);
        document.removeEventListener('mouseup', onMouseUp);

        if (dotNetRef && dotNetRef.invokeMethodAsync) {
          dotNetRef.invokeMethodAsync('OnResizeEnd', currentPct);
        }
        if (options.onResizeEnd) {
          options.onResizeEnd(currentPct);
        }

        window.dispatchEvent(new Event('resize'));
      };

      resizerEl.addEventListener('mousedown', onMouseDown);
      resizerEl._aclResizerDispose = function () {
        resizerEl.removeEventListener('mousedown', onMouseDown);
        document.removeEventListener('mousemove', onMouseMove);
        document.removeEventListener('mouseup', onMouseUp);
        document.body.style.userSelect = '';
        document.body.style.cursor = '';
        delete resizerEl._aclResizerDispose;
      };
    },

    destroy: function (resizerEl) {
      if (resizerEl && typeof resizerEl._aclResizerDispose === 'function') {
        resizerEl._aclResizerDispose();
      }
    }
  };

  window.AclEdgeResizer = {
    bind: function (handle, options) {
      if (!handle || handle.dataset.aclEdgeBound === '1') return;
      const min = options.min;
      const max = options.max;
      const edge = options.edge;
      const vertical = edge === 'Top';
      const target = handle.parentElement;
      if (!target || !target.parentElement)
        throw new Error('AclEdgeResizer must sit inside the element it resizes.');
      handle.dataset.aclEdgeBound = '1';

      const limit = function (value) {
        const room = vertical ? target.parentElement.clientHeight : target.parentElement.clientWidth;
        let cap = Math.min(max, room);
        if (options.maxViewportRatio > 0)
          cap = Math.min(cap, (vertical ? window.innerHeight : window.innerWidth) * options.maxViewportRatio);
        return Math.max(min, Math.min(value, cap));
      };

      const read = function () {
        return vertical ? target.offsetHeight : target.offsetWidth;
      };

      const write = function (value) {
        const next = limit(value) + 'px';
        if (vertical) {
          target.style.height = next;
          target.style.minHeight = next;
          target.style.maxHeight = next;
          return;
        }
        target.style.width = next;
        target.style.minWidth = next;
        target.style.maxWidth = next;
      };

      if (options.storageKey) {
        const saved = parseInt(localStorage.getItem(options.storageKey), 10);
        if (saved >= min && saved <= max) write(saved);
      }

      let dragging = false;
      let startPos = 0;
      let startSize = 0;

      const onDown = function (e) {
        if (e.button !== 0) return;
        dragging = true;
        startPos = vertical ? e.clientY : e.clientX;
        startSize = read();
        handle.classList.add('is-resizing');
        document.body.classList.add(vertical ? 'acl-edge-resizing-row' : 'acl-edge-resizing');
        handle.setPointerCapture(e.pointerId);
        e.preventDefault();
      };

      const onMove = function (e) {
        if (!dragging) return;
        const current = vertical ? e.clientY : e.clientX;
        const delta = edge === 'Right' ? current - startPos : startPos - current;
        write(startSize + delta);
      };

      const onUp = function () {
        if (!dragging) return;
        dragging = false;
        handle.classList.remove('is-resizing');
        document.body.classList.remove('acl-edge-resizing', 'acl-edge-resizing-row');
        if (options.storageKey) localStorage.setItem(options.storageKey, String(Math.round(read())));
      };

      handle.addEventListener('pointerdown', onDown);
      handle.addEventListener('pointermove', onMove);
      handle.addEventListener('pointerup', onUp);
      handle.addEventListener('pointercancel', onUp);
      handle._aclEdgeDispose = function () {
        handle.removeEventListener('pointerdown', onDown);
        handle.removeEventListener('pointermove', onMove);
        handle.removeEventListener('pointerup', onUp);
        handle.removeEventListener('pointercancel', onUp);
        document.body.classList.remove('acl-edge-resizing', 'acl-edge-resizing-row');
        delete handle._aclEdgeDispose;
        delete handle.dataset.aclEdgeBound;
      };
    },

    destroy: function (handle) {
      if (handle && typeof handle._aclEdgeDispose === 'function') {
        handle._aclEdgeDispose();
      }
    }
  };
})();
