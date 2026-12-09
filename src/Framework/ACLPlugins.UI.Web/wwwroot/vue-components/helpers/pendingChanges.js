// One leave policy for list drafts and dialog forms, scoped to the DOM being replaced.
// SFC loader and native ES-module imports must share the same page registry.
const state = window.__aclPendingChanges ??= { editors: new Set(), confirmation: null, listening: false };
const editors = state.editors;
export function registerPendingChanges(editor) {
  editors.add(editor);
  return () => editors.delete(editor);
}
function affected(root) {
  return [...editors].filter(editor => !root || root.contains(editor.element));
}
export async function confirmLeave(root = null) {
  if (state.confirmation) return false;
  state.confirmation = (async () => {
    const entries = affected(root);
    if (entries.some(editor => editor.isSaving())) {
      await window.HostUI.showMessageBoxAsync('正在保存，请稍候再离开', '提示', 'warning');
      return false;
    }
    const dirty = entries.filter(editor => editor.hasChanges());
    if (!dirty.length) return true;
    if (!await window.HostUI.confirmAsync('未保存的修改', '离开将丢弃未保存的修改，是否继续？')) return false;
    // The confirmation is asynchronous: a save may have started while it was open.
    if (entries.some(editor => editor.isSaving())) return false;
    await Promise.all(dirty.map(editor => editor.discard()));
    return true;
  })();
  try { return await state.confirmation; }
  finally { state.confirmation = null; }
}

if (!state.listening) {
  state.listening = true;
  window.addEventListener('beforeunload', event => {
    if ([...editors].some(editor => editor.isSaving() || editor.hasChanges())) {
      event.preventDefault();
      event.returnValue = '';
    }
  });
}

// Application refreshes can await the shared dialog before unloading the document.
export async function reloadPage() {
  if (!await confirmLeave()) return false;
  window.location.reload();
  return true;
}

if (!state.keyboardListening) {
  state.keyboardListening = true;
  window.addEventListener('keydown', async event => {
    const refresh = event.key === 'F5' || ((event.ctrlKey || event.metaKey) && event.key?.toLowerCase() === 'r');
    if (!refresh || event.defaultPrevented || event.altKey) return;
    if (![...editors].some(editor => editor.isSaving() || editor.hasChanges())) return;
    // Cancel the native refresh synchronously, before awaiting the HostUI dialog.
    event.preventDefault();
    await reloadPage();
  }, true);
}
