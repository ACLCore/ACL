import { loadCompleteCollection } from './loadCompleteCollection.js';

/**
 * 子表「从目录追加」命令的公共骨架：拉已有行 → 打开框架查找弹窗 → 去掉已有 → 提交 → 提示并刷新。
 * 各命令只声明差异（查哪张目录、已有行怎么查、提交什么 payload、量词说法），
 * 不要再各抄一份分页循环和 added / rejected 提示。
 */

const PAGE_SIZE = 200;
const MAX_PAGES = 20;

function pickField(row, field) {
  if (!row || !field) return null;
  const camel = field.charAt(0).toLowerCase() + field.slice(1);
  const pascal = field.charAt(0).toUpperCase() + field.slice(1);
  return row[field] ?? row[camel] ?? row[pascal] ?? null;
}

function isPresent(value) {
  if (value == null) return false;
  const text = String(value).trim();
  return text !== '';
}

function isSavedParent(value) {
  return isPresent(value) && String(value).trim() !== '0';
}

/** 子表已有行的键。翻页取完，用来默认勾上、禁止取消勾选，并在提交前去重。 */
async function loadExistingKeys(parentId, existing) {
  const rows = await loadCompleteCollection(async (page,pageSize)=>{
    const params=new URLSearchParams({filter:`${existing.parentField} eq ${parentId}`,pageIndex:String(page),pageSize:String(pageSize)});
    if(existing.viewCode)params.set('viewCode',existing.viewCode);
    const res=await fetch(`/api/data/${existing.entity}/list?${params}`);
    if(!window.AclApi?.readPagedApi)throw new Error('分页响应读取器未初始化');
    return window.AclApi.readPagedApi(res);
  },{pageSize:PAGE_SIZE,maxPages:MAX_PAGES});
  return rows.map(row=>pickField(row,existing.keyField)).filter(isPresent).map(key=>String(key).trim());
}

/**
 * @param {{
 *   keyField?: string,
 *   noun: string,
 *   unit: string,
 *   verb?: string,
 *   parentNoun: string,
 *   existing?: { entity: string, parentField: string, keyField: string, viewCode?: string },
 *   parameters?: (parentId: string, context: object) => object,
 *   unsavedReady?: (context: object) => string,
 *   normalizeKey?: (key: string|number) => string,
 *   stageKeyField?: string,
 *   buildPayload: (parentId: string, keys: string[]) => object
 * }} config
 *
 * 暂存模式：上下文提供 stageRows(keyField, picks) 时（编辑弹窗、主从页子表），不调后端、不要求主记录已保存，
 * 只把选中的目录行交给宿主追加到本地子表，随主记录点「确定/保存」一次提交。
 * stagedKeys(keyField) 返回本地子表当前已有的键，用于默认勾上和去重。
 * @returns {{ canExecute: (context: object) => boolean, execute: (context: object) => Promise<void> }}
 */
export function createLinkAppendCommand(config) {
  const {
    keyField = 'id',
    noun,
    unit,
    verb = '添加',
    parentNoun,
    existing = null,
    parameters = null,
    normalizeKey = (key) => String(key).trim(),
    buildPayload,
    stageKeyField = existing?.keyField || null,
    // 候选目录要靠主记录 Id 在服务端过滤（如组成员候选按组的组织），主记录没保存前没法选。
    stageNeedsParent = false,
    unsavedReady = null
  } = config;
  async function pick(options,context) {
    if(typeof context.select!=='function')throw new Error('命令未提供选择入口');
    const values=Object.fromEntries(Object.entries(options.parameters || {}).filter(([,value])=>value!=='' && value!=null));
    const result=await context.select({parameters:values,initialKeys:options.initialSelectedKeys,lockedKeys:options.disabledKeys});
    if(result)await options.onConfirmed(result.items.map(item=>item.data));
  }

  function isStaged(context) {
    return typeof context?.stageRows === 'function' && !!stageKeyField;
  }

  function canExecute(context) {
    return isStaged(context) || isSavedParent(context?.parentId);
  }

  async function executeStaged(context) {
    const parentId = isSavedParent(context.parentId) ? String(context.parentId) : '';
    if (stageNeedsParent && !parentId) {
      context.$toast?.warning(`请先保存${parentNoun}，再${verb}${noun}`);
      return;
    }
    if (!parentId && typeof unsavedReady === 'function') {
      const warning = unsavedReady(context);
      if (warning) {
        context.$toast?.warning(warning);
        return;
      }
    }
    const current = typeof context.stagedKeys === 'function'
      ? (context.stagedKeys(stageKeyField) || []).filter(isPresent).map(k => String(k).trim())
      : [];
    const taken = new Set(current.map(normalizeKey));
    try {
      await pick({
        initialSelectedKeys: current,
        disabledKeys: current,
        parameters: parameters ? parameters(parentId, context) : {},
        onConfirmed: async (rows) => {
          const picks = [];
          for (const row of rows || []) {
            const key = pickField(row, keyField);
            if (!isPresent(key) || taken.has(normalizeKey(key))) continue;
            taken.add(normalizeKey(key));
            // 列名和目录字段名对不上时由宿主按视图声明的回填映射对齐，这里原样交出目录行。
            picks.push({ key: String(key).trim(), source: row });
          }
          if (picks.length === 0) {
            context.$toast?.warning(`请先选择${noun}`);
            return;
          }
          await context.stageRows(stageKeyField, picks);
        }
      }, context);
    } catch (err) {
      context.$toast?.error(err?.message || `无法打开${noun}选择`);
    }
  }

  // 命令网关在结果带 Data 时只回传 Data，后端的 Refresh 到不了前端，这里按 added / rejected 自己提示。
  async function submit(context, payload) {
    const data = await context.executeHandler(payload);
    const added = (data && (data.added || data.Added)) || [];
    const rejected = (data && (data.rejected || data.Rejected)) || [];

    if (added.length > 0) {
      context.$toast?.success(rejected.length > 0
        ? `已${verb} ${added.length} ${unit}，${rejected.length} 项未${verb}`
        : `已${verb} ${added.length} ${unit}`);
      if (typeof context.refresh === 'function') await context.refresh();
    } else if (rejected.length > 0) {
      const reason = rejected
        .map(r => `${r.input || r.Input || ''} ${r.reason || r.Reason || ''}`.trim())
        .join('；');
      context.$toast?.warning(reason || `没有可${verb}的${noun}`);
    }
    return data;
  }

  async function execute(context) {
    if (isStaged(context)) {
      await executeStaged(context);
      return;
    }
    if (!canExecute(context)) {
      context.$toast?.warning(`请先在上方选中一个${parentNoun}`);
      return;
    }

    const parentId = String(context.parentId);
    try {
      const assigned = existing ? await loadExistingKeys(parentId, existing) : [];
      const taken = new Set(assigned.map(normalizeKey));
      await pick({
        initialSelectedKeys: assigned,
        disabledKeys: assigned,
        parameters: parameters ? parameters(parentId, context) : {},
        onConfirmed: async (rows) => {
          try {
            const keys = (rows || [])
              .map(row => pickField(row, keyField))
              .filter(key => isPresent(key) && !taken.has(normalizeKey(key)))
              .map(key => String(key).trim());
            if (keys.length === 0) {
              context.$toast?.warning(`请先选择${noun}`);
              return;
            }
            await submit(context, buildPayload(parentId, keys));
          } catch (err) {
            context.$toast?.error(err?.message || `${verb}${noun}失败`);
          }
        }
      }, context);
    } catch (err) {
      context.$toast?.error(err?.message || `无法打开${noun}选择`);
    }
  }

  return { canExecute, execute, supportsStaging: !!stageKeyField, stageNeedsParent: !!stageNeedsParent };
}
