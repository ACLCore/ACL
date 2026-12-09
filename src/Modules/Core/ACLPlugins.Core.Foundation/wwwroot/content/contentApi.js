/**
 * 内容项 / 系统设置的浏览器调用。业务在 C# 的 IContentManager、ISiteSettingsService，这里只解 HTTP 信封。
 * vue3-sfc-loader 按 ES module 加载本文件。
 */
async function read(res) {
  const parsed = window.AclApi
    ? await window.AclApi.readApi(res)
    : { ok: res.ok, data: await res.json().catch(() => null), message: res.statusText, code: String(res.status) };
  if (!parsed.ok) {
    const error = new Error(parsed.message || '请求失败');
    error.code = parsed.code;
    error.data = parsed.data;
    throw error;
  }
  return parsed.data;
}

export function contentGet(path) {
  return fetch(path).then(read);
}

export function contentSend(path, method, body) {
  return fetch(path, {
    method,
    headers: { 'Content-Type': 'application/json' },
    body: body == null ? undefined : JSON.stringify(body)
  }).then(read);
}
