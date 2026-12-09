export function openAttachmentPreview(file) {
  const raw = file?.id ?? file?.Id;
  const id = raw != null ? String(raw) : '';
  if (!id || id === '0') return;
  window.HostUI.dispatchCommand('AttachmentPreview', { id });
}
