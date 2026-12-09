// Explicit copy actions export text only, without table HTML from the browser selection.
export async function copyPlainText(text) {
  if (navigator.clipboard?.writeText) {
    try {
      await navigator.clipboard.writeText(text);
      return;
    } catch (_) {
      // HTTP pages and browsers with restricted Clipboard API access can still copy on a click.
    }
  }

  const focused = document.activeElement;
  const field = document.createElement('textarea');
  field.value = text;
  field.readOnly = true;
  field.tabIndex = -1;
  field.style.cssText = 'position:fixed;left:-9999px;top:0;opacity:0;pointer-events:none';
  document.body.appendChild(field);
  try {
    field.focus({ preventScroll: true });
    field.select();
    if (!document.execCommand('copy')) throw new Error('Clipboard copy failed');
  } finally {
    field.remove();
    focused?.focus?.({ preventScroll: true });
  }
}
