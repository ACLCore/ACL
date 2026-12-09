/**
 * 表格配置持久化 (列宽/列排序/重置视图) 辅助模块
 * 双轨持久化：localStorage 即时缓存 + 服务端数据库跨设备漫游
 */

const LOCAL_STORAGE_PREFIX = 'acl_table_cfg_';

export async function fetchTableConfig(tableId) {
  if (!tableId) return null;
  const localKey = LOCAL_STORAGE_PREFIX + tableId;

  try {
    const res = await fetch(`/api/table-config/get/${tableId}`);
    const api = window.AclApi ? await window.AclApi.readApi(res) : { ok: res.ok, data: await res.json().catch(() => null) };
    if (api.ok && api.data) {
      const raw = api.data.configJson || api.data.ConfigJson;
      if (raw && typeof raw === 'string') {
        try {
          const parsed = JSON.parse(raw);
          if (parsed && (parsed.columns || Array.isArray(parsed))) {
            try { localStorage.setItem(localKey, raw); } catch (_) {}
            return parsed;
          }
        } catch (e) {
          // ignore parse error
        }
      } else if (api.data.columns) {
        try { localStorage.setItem(localKey, JSON.stringify(api.data)); } catch (_) {}
        return api.data;
      }
    }
  } catch (err) {
    console.warn(`[tableConfigHelper] 获取服务端表格配置失败 (${tableId}):`, err);
  }

  // 兜底：从本地 localStorage 读取
  try {
    const local = localStorage.getItem(localKey);
    if (local) {
      const parsed = JSON.parse(local);
      if (parsed && (parsed.columns || Array.isArray(parsed))) {
        return parsed;
      }
    }
  } catch (_) {}

  return null;
}

export async function saveTableConfig(tableId, columnsConfig) {
  if (!tableId) return;
  const localKey = LOCAL_STORAGE_PREFIX + tableId;
  const jsonStr = typeof columnsConfig === 'string' ? columnsConfig : JSON.stringify(columnsConfig);

  // 1. 同步写入 localStorage（秒级响应 + 离线/未登录兜底）
  try {
    localStorage.setItem(localKey, jsonStr);
  } catch (_) {}

  // 2. 异步持久化到服务端数据库
  try {
    await fetch(`/api/table-config/save`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        tableId: tableId,
        configJson: jsonStr
      })
    });
  } catch (err) {
    console.warn(`[tableConfigHelper] 保存表格配置到服务端失败 (${tableId}):`, err);
  }
}

export async function resetTableConfig(tableId) {
  if (!tableId) return false;
  const localKey = LOCAL_STORAGE_PREFIX + tableId;

  try {
    localStorage.removeItem(localKey);
  } catch (_) {}

  try {
    const res = await fetch(`/api/table-config/reset/${tableId}`, {
      method: 'POST'
    });
    if (window.AclApi) {
      const api = await window.AclApi.readApi(res);
      return api.ok;
    }
    return res.ok;
  } catch (err) {
    console.warn(`[tableConfigHelper] 重置表格配置失败 (${tableId}):`, err);
    return true; // 本地已清空，依然算成功重置
  }
}
