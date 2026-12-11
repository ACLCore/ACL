/**
 * 统一解析插件 API 信封：{ isSuccess, data, error: { code, message, exception, timestamp } }
 * vue3-sfc-loader 不能解析 ES module，本文件必须是普通脚本。
 */
(function (global) {
  function unwrapApi(json) {
    if (json == null || typeof json !== 'object') {
      return { ok: false, data: null, message: '', code: null, errors: null };
    }

    const error = json.error || json.Error || null;
    const ok = json.isSuccess === true || json.IsSuccess === true;
    const message = (error && (error.message || error.Message))
      || json.message
      || json.Message
      || json.errorMessage
      || '';
    const code = (error && (error.code || error.Code))
      || json.code
      || json.errorCode
      || null;
    const data = json.data !== undefined ? json.data : json.Data;
    const errors = json.errors || json.Errors || (error && error.errors) || null;

    return { ok, data, message, code, errors, exception: error?.exception || error?.Exception || null, raw: json };
  }

  async function readApi(res) {
    const json = await res.json().catch(() => null);
    const parsed = unwrapApi(json);
    if (!res.ok && parsed.ok) {
      parsed.ok = false;
      parsed.message = parsed.message || res.statusText;
      parsed.code = parsed.code || String(res.status);
    }
    return parsed;
  }

  /** 从已解包 data 或旧版直出分页体中提取 items/total（兼容 ApiResponse 信封前后两种形态） */
  function extractPaged(data) {
    if (data == null) {
      return { items: [], total: 0, pageIndex: 1, pageSize: 50 };
    }
    if (Array.isArray(data)) {
      return { items: data, total: data.length, pageIndex: 1, pageSize: data.length || 50 };
    }
    return {
      items: data.items || data.Items || [],
      total: data.total ?? data.Total ?? 0,
      pageIndex: data.pageIndex ?? data.PageIndex ?? 1,
      pageSize: data.pageSize ?? data.PageSize ?? 50
    };
  }

  async function readPagedApi(res) {
    const parsed = await readApi(res);
    const paged = parsed.ok ? extractPaged(parsed.data) : { items: [], total: 0, pageIndex: 1, pageSize: 50 };
    return Object.assign(parsed, paged);
  }

  function extractErrorMessage(json) {
    if (json == null || typeof json !== 'object') return '';
    const error = json.error || json.Error || null;
    const message = (error && (error.message || error.Message))
      || json.message
      || json.Message
      || json.errorMessage
      || '';
    if (!message) return '';
    const code = (error && (error.code || error.Code)) || json.code || json.errorCode || null;
    const traceId = error && (error.traceId || error.TraceId);
    const tail = [code ? '错误码 ' + code : null, traceId ? '追踪号 ' + traceId : null].filter(Boolean);
    return tail.length ? message + '（' + tail.join('，') + '）' : message;
  }

  function errorText(json, fallback) {
    return extractErrorMessage(json) || (fallback !== undefined ? fallback : '请求失败');
  }

  global.AclApi = { unwrapApi, readApi, extractPaged, readPagedApi, extractErrorMessage, errorText };
})(window);
