/**
 * Fluent 2 InfoLabel Popover Manager
 * 纯原生实现微软官方 Fluent 2 InfoLabel 交互：
 * 1. 弹出卡片式浮层 (Fluent Popover Surface with Arrow)
 * 2. 默认方向为 top（在上方弹出，若顶部空间不足则自动翻转至下方 bottom）
 * 3. 支持 top / bottom / left / right 四方向悬浮与自动边界翻转
 * 4. 点击 ⓘ 按钮切换显示/固定
 * 5. 悬停 ⓘ 延时显示
 * 6. 按 Escape 或点击外部区域自动关闭
 */

let popoverEl = null;
let currentTrigger = null;
let currentPlacement = 'top';
let isPinned = false;
let hoverTimer = null;
let hideTimer = null;

function injectStyles() {
  if (document.getElementById('acl-fluent-info-popover-style')) return;
  const style = document.createElement('style');
  style.id = 'acl-fluent-info-popover-style';
  style.textContent = `
    .acl-fluent-info-popover {
      position: fixed;
      z-index: 1000000;
      background-color: var(--acl-color-bg-card, #ffffff);
      color: var(--acl-color-text-primary, #242424);
      border: 1px solid var(--acl-color-border-subtle, #e0e0e0);
      border-radius: 6px;
      box-shadow: 0 0 2px rgba(0, 0, 0, 0.12), 0 8px 16px rgba(0, 0, 0, 0.14);
      padding: 8px 12px;
      font-size: 12px;
      line-height: 16px;
      font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", sans-serif;
      max-width: 280px;
      word-break: break-word;
      white-space: normal;
      pointer-events: auto;
      opacity: 0;
      visibility: hidden;
      transform: scale(0.96);
      transition: opacity 0.12s cubic-bezier(0.33, 0, 0, 1), transform 0.12s cubic-bezier(0.33, 0, 0, 1), visibility 0.12s;
      box-sizing: border-box;
    }

    .acl-fluent-info-popover.is-visible {
      opacity: 1;
      visibility: visible;
      transform: scale(1);
    }

    .acl-fluent-info-popover-arrow {
      position: absolute;
      width: 10px;
      height: 10px;
      background-color: var(--acl-color-bg-card, #ffffff);
      border: 1px solid var(--acl-color-border-subtle, #e0e0e0);
      transform: rotate(45deg);
      z-index: 0;
      pointer-events: none;
    }

    .acl-fluent-info-popover[data-placement="top"] .acl-fluent-info-popover-arrow {
      bottom: -6px;
      border-left: none;
      border-top: none;
    }

    .acl-fluent-info-popover[data-placement="bottom"] .acl-fluent-info-popover-arrow {
      top: -6px;
      border-right: none;
      border-bottom: none;
    }

    .acl-fluent-info-popover[data-placement="right"] .acl-fluent-info-popover-arrow {
      left: -6px;
      border-top: none;
      border-right: none;
    }

    .acl-fluent-info-popover[data-placement="left"] .acl-fluent-info-popover-arrow {
      right: -6px;
      border-left: none;
      border-bottom: none;
    }

    .acl-fluent-info-popover-content {
      position: relative;
      z-index: 1;
      color: var(--acl-color-text-primary, #242424);
      font-size: 12px;
      line-height: 1.45;
    }
  `;
  document.head.appendChild(style);
}

function ensurePopover() {
  if (popoverEl) return popoverEl;
  injectStyles();

  popoverEl = document.createElement('div');
  popoverEl.className = 'acl-fluent-info-popover';
  popoverEl.innerHTML = `
    <div class="acl-fluent-info-popover-arrow"></div>
    <div class="acl-fluent-info-popover-content"></div>
  `;
  document.body.appendChild(popoverEl);

  // 点击外部关闭
  document.addEventListener('pointerdown', (e) => {
    if (!popoverEl || !popoverEl.classList.contains('is-visible')) return;
    if (popoverEl.contains(e.target)) return;
    if (currentTrigger && currentTrigger.contains(e.target)) return;
    closeInfoPopover(true);
  });

  // ESC 按键关闭
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') closeInfoPopover(true);
  });

  // 窗口滚动或尺寸变化时关闭
  window.addEventListener('resize', () => closeInfoPopover(true), { passive: true });
  window.addEventListener('scroll', () => closeInfoPopover(true), { passive: true, capture: true });

  // 鼠标移入浮层本身时保持显示
  popoverEl.addEventListener('mouseenter', () => {
    if (hideTimer) {
      clearTimeout(hideTimer);
      hideTimer = null;
    }
  });

  popoverEl.addEventListener('mouseleave', () => {
    if (!isPinned) {
      closeInfoPopover(false, 150);
    }
  });

  return popoverEl;
}

function updatePosition(triggerEl, popover, preferredPlacement = 'top') {
  const rect = triggerEl.getBoundingClientRect();
  const arrow = popover.querySelector('.acl-fluent-info-popover-arrow');

  const popoverWidth = popover.offsetWidth || 220;
  const popoverHeight = popover.offsetHeight || 50;
  const gap = 8;

  let placement = (preferredPlacement || 'top').toLowerCase();

  // 智能避让与翻转判断（默认 top，若顶部空间不足自动转为 bottom）
  if (placement === 'top') {
    if (rect.top - popoverHeight - gap < 10 && rect.bottom + popoverHeight + gap <= window.innerHeight - 10) {
      placement = 'bottom';
    }
  } else if (placement === 'bottom') {
    if (rect.bottom + popoverHeight + gap > window.innerHeight - 10 && rect.top - popoverHeight - gap >= 10) {
      placement = 'top';
    }
  } else if (placement === 'left') {
    if (rect.left - popoverWidth - gap < 10 && rect.right + popoverWidth + gap <= window.innerWidth - 10) {
      placement = 'right';
    }
  } else if (placement === 'right') {
    if (rect.right + popoverWidth + gap > window.innerWidth - 10 && rect.left - popoverWidth - gap >= 10) {
      placement = 'left';
    }
  }

  let top = 0;
  let left = 0;

  if (placement === 'top') {
    top = rect.top - popoverHeight - gap;
    left = rect.left + (rect.width / 2) - (popoverWidth / 2);
  } else if (placement === 'bottom') {
    top = rect.bottom + gap;
    left = rect.left + (rect.width / 2) - (popoverWidth / 2);
  } else if (placement === 'left') {
    left = rect.left - popoverWidth - gap;
    top = rect.top + (rect.height / 2) - (popoverHeight / 2);
  } else if (placement === 'right') {
    left = rect.right + gap;
    top = rect.top + (rect.height / 2) - (popoverHeight / 2);
  }

  // 视口安全边距收敛
  const maxLeft = window.innerWidth - popoverWidth - 12;
  const maxTop = window.innerHeight - popoverHeight - 12;
  const clampedLeft = Math.max(12, Math.min(left, maxLeft));
  const clampedTop = Math.max(12, Math.min(top, maxTop));

  popover.style.top = `${Math.round(clampedTop)}px`;
  popover.style.left = `${Math.round(clampedLeft)}px`;
  popover.setAttribute('data-placement', placement);

  if (arrow) {
    if (placement === 'top' || placement === 'bottom') {
      const triggerCenter = rect.left + (rect.width / 2);
      const arrowLeft = triggerCenter - clampedLeft - 5;
      arrow.style.left = `${Math.round(Math.max(8, Math.min(arrowLeft, popoverWidth - 18)))}px`;
      arrow.style.top = '';
    } else {
      const triggerCenterY = rect.top + (rect.height / 2);
      const arrowTop = triggerCenterY - clampedTop - 5;
      arrow.style.top = `${Math.round(Math.max(8, Math.min(arrowTop, popoverHeight - 18)))}px`;
      arrow.style.left = '';
    }
  }
}

export function openInfoPopover(triggerEl, text, pin = false, placement = 'top') {
  if (!triggerEl || !text) return;

  if (hideTimer) {
    clearTimeout(hideTimer);
    hideTimer = null;
  }

  const el = ensurePopover();
  const contentBox = el.querySelector('.acl-fluent-info-popover-content');
  contentBox.textContent = text;

  currentTrigger = triggerEl;
  currentPlacement = placement || 'top';
  isPinned = pin;

  el.classList.add('is-visible');
  updatePosition(triggerEl, el, currentPlacement);
}

export function closeInfoPopover(force = false, delay = 0) {
  if (hoverTimer) {
    clearTimeout(hoverTimer);
    hoverTimer = null;
  }

  if (isPinned && !force) return;

  if (delay > 0) {
    hideTimer = setTimeout(() => {
      if (popoverEl) {
        popoverEl.classList.remove('is-visible');
        currentTrigger = null;
        isPinned = false;
      }
    }, delay);
    return;
  }

  if (popoverEl) {
    popoverEl.classList.remove('is-visible');
    currentTrigger = null;
    isPinned = false;
  }
}

export function toggleInfoPopover(triggerEl, text, placement = 'top') {
  if (currentTrigger === triggerEl && popoverEl && popoverEl.classList.contains('is-visible')) {
    closeInfoPopover(true);
  } else {
    openInfoPopover(triggerEl, text, true, placement);
  }
}

export function onInfoMouseEnter(triggerEl, text, placement = 'top') {
  if (hideTimer) {
    clearTimeout(hideTimer);
    hideTimer = null;
  }
  if (isPinned && currentTrigger === triggerEl) return;

  hoverTimer = setTimeout(() => {
    openInfoPopover(triggerEl, text, false, placement);
  }, 150);
}

export function onInfoMouseLeave() {
  if (hoverTimer) {
    clearTimeout(hoverTimer);
    hoverTimer = null;
  }
  if (!isPinned) {
    closeInfoPopover(false, 150);
  }
}

// 挂载至全局对象，便于多处调用
if (typeof window !== 'undefined') {
  window.AclInfoPopover = {
    open: openInfoPopover,
    close: closeInfoPopover,
    toggle: toggleInfoPopover,
    onMouseEnter: onInfoMouseEnter,
    onMouseLeave: onInfoMouseLeave
  };
}
