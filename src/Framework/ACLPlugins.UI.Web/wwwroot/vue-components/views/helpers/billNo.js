/**
 * 点新增时按页面编码规则发号，写入单号字段。保存时若已有号则不再发。
 * vue3-sfc-loader 不能解析 ES module，本文件必须是普通脚本（与 apiResponse.js 相同）。
 */
(function (global) {
  function hasNumberRule(uiConfig) {
    return !!(uiConfig && (uiConfig.hasNumberRule || uiConfig.HasNumberRule));
  }

  async function fill(record, pageCode, entityName) {
    if (!record || !entityName) {
      return { ok: false, value: '', message: 'entityName 必填' };
    }
    try {
      const params = new URLSearchParams();
      params.set('entityName', entityName);
      if (pageCode) params.set('pageCode', pageCode);
      const res = await fetch(`/api/page-config/generate-no?${params.toString()}`, { method: 'POST' });
      const api = global.AclApi
        ? await global.AclApi.readApi(res)
        : { ok: res.ok, data: await res.json().catch(() => null), message: res.statusText };
      const data = api && api.data ? api.data : {};
      const propertyName = data.propertyName || data.PropertyName || '';
      const value = data.value || data.Value || '';
      if (api.ok && value && propertyName) {
        // 与 columnSchema.setRowFieldValue 同一约定：两种大小写各存一份。
        // 本文件是普通脚本，不能 import，所以在这里写开。
        record[propertyName] = value;
        const camel = propertyName.charAt(0).toLowerCase() + propertyName.slice(1);
        const pascal = propertyName.charAt(0).toUpperCase() + propertyName.slice(1);
        if (camel !== propertyName) record[camel] = value;
        if (pascal !== propertyName) record[pascal] = value;
      }
      return { ok: !!api.ok, value, message: (api && api.message) || '' };
    } catch (e) {
      return { ok: false, value: '', message: e && e.message ? e.message : '' };
    }
  }

  async function tryFill(record, uiConfig, entityName) {
    if (!hasNumberRule(uiConfig)) {
      return { ok: true, skipped: true, value: '', message: '' };
    }
    return fill(
      record,
      (uiConfig && (uiConfig.pageCode || uiConfig.PageCode)) || '',
      entityName);
  }

  global.AclBillNo = { hasNumberRule, fill, tryFill };
})(window);
