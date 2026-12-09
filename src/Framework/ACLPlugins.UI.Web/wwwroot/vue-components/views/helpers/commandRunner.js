import { openSelectionDialog } from '../../helpers/aclDialogHost.js';
/**
 * 命令模块动态加载与运行桥接辅助模块
 */

const dynamicImport = new Function('url', 'return import(url)');
const commandModulesMap = {};

function importCommandScript(scriptUrl) {
  const url = scriptUrl.includes('?') ? scriptUrl : `${scriptUrl}?t=${Date.now()}`;
  return dynamicImport(url);
}

function processCommandResult(res, context) {
  if (!res || typeof res !== 'object') return;

  const action = res.Action || res.action;
  const url = res.Url || res.url;
  const message = res.Message || res.message;
  const severity = res.Severity || res.severity || 'success';
  const refreshTable = res.RefreshTable || res.refreshTable;

  if (action === 'Navigate' && url) {
    const title = res.Title || res.title || (res.Data && (res.Data.title || res.Data.Title)) || '';
    if (window.HostUI && typeof window.HostUI.openTab === 'function') {
      window.HostUI.openTab(url, title);
    } else if (window.HostUI && typeof window.HostUI.navigateTo === 'function') {
      window.HostUI.navigateTo(url);
    } else {
      window.location.href = url;
    }
  } else if (action === 'Toast' && message && context.$toast) {
    const fn = context.$toast[severity] || context.$toast.success;
    fn.call(context.$toast, message);
  } else if (action === 'Refresh' && context.refresh) {
    if (message && context.$toast) {
      context.$toast.success(message);
    }
    context.refresh();
  }

  if (refreshTable && action !== 'Refresh' && context.refresh) {
    context.refresh();
  }
}

export async function preloadCommandModules(commands) {
  if (!commands || !Array.isArray(commands)) return false;
  let hasLoadedNew = false;
  for (const cmd of commands) {
    if (cmd.scriptUrl && !commandModulesMap[cmd.code]) {
      try {
        const mod = await importCommandScript(cmd.scriptUrl);
        commandModulesMap[cmd.code] = mod;
        hasLoadedNew = true;
      } catch (err) {
        // 允许隐式降级由 C# Handler 驱动
      }
    }
  }
  return hasLoadedNew;
}

/** 已加载的命令模块（没有前端脚本的命令返回 null）。 */
export function getCommandModule(code) {
  return commandModulesMap[code] || null;
}

export function isCommandDisabled(cmd, context) {
  if (!cmd) return false;
  // 子表必须先有主记录。没有父键时，所有子表命令都不可执行，
  // 不依赖每个业务命令重复声明 RequireParent。
  if (context.parentField && !isPresentId(context.parentId)) return true;
  if (cmd.requireParent && context.parentField && !context.parentId) return true;
  const action = cmd.builtInAction || cmd.BuiltInAction;
  if (action === 'DeleteRow' || cmd.code === 'Delete' || cmd.code === 'DeleteRow') {
    const hasChecked = !!(context.selectedRows && context.selectedRows.length > 0);
    const hasCurrent = !!context.currentRow;
    return !hasChecked && !hasCurrent;
  }
  const mod = commandModulesMap[cmd.code];
  if (mod && typeof mod.canExecute === 'function') {
    return !mod.canExecute(context);
  }
  return false;
}

function isPresentId(id) {
  return id !== null && id !== undefined && id !== '' && id !== 0 && id !== '0';
}

export async function runCustomCommand(cmd, context) {
  const commandModule = commandModulesMap[cmd.code]
    || (cmd.scriptUrl ? (await importCommandScript(cmd.scriptUrl).catch(() => null)) : null);

  const executeBackend = async (payload) => {
    if (!window.HostUI?.executeCommand) throw new Error("HostUI Bridge 未初始化");
    const res = await window.HostUI.executeCommand(cmd.code, payload);
    processCommandResult(res, context);
    return res?.data ?? res?.Data ?? res;
  };

  const fullContext = {
    ...context,
    commandCode: cmd.code,
    executeHandler: executeBackend
  };

  fullContext.select = ({parameters={},initialKeys=[],lockedKeys=[],multiple}={}) => {
    if(!cmd.selection?.sourceKey)throw new Error('命令未绑定选择数据源');
    return openSelectionDialog({sourceKey:cmd.selection.sourceKey,parameters,initialKeys,lockedKeys,
      multiple:multiple ?? cmd.selection.multiple,authorizationContext:context.authorizationContext},fullContext);
  };

  if (commandModule) {
    if (commandModule.canExecute && !commandModule.canExecute(fullContext)) return;
    if (typeof commandModule.execute === 'function') {
      await commandModule.execute(fullContext);
    }
  } else if (cmd.requiresBlazorCircuit && window.HostUI && typeof window.HostUI.dispatchCommand === 'function') {
    await window.HostUI.dispatchCommand(cmd.code, {
      entityName: context.entityName,
      domainName: context.domainName || ''
    });
  } else {
    // 🌟 后端直驱降级模式：当没有自定义 JS 模块时，直接呼叫 C# Handler 并自动解包 CommandResult 指令
    let payload = (context.selectedRows || []).map(r => r.id || r.Id);
    if (payload.length === 0) {
      const cid = (context.currentRow && (context.currentRow.id || context.currentRow.Id)) || context.selectedRowId;
      if (cid != null && String(cid).trim() !== '' && String(cid) !== '0') {
        payload = [cid];
      }
    }
    await executeBackend(payload);
  }
}

export function groupToolbarCommands(commands, groups) {
  const declared = new Map();
  for (const group of groups || []) {
    const code = group?.code || group?.Code;
    if (code) declared.set(code, group);
  }
  const placed = new Map();
  const entries = [];
  for (const command of commands || []) {
    const groupCode = command?.group || command?.Group;
    if (!groupCode) {
      entries.push({ kind: 'command', key: command.code || command.Code, command });
      continue;
    }
    let entry = placed.get(groupCode);
    if (!entry) {
      const meta = declared.get(groupCode) || {};
      entry = {
        kind: 'group',
        key: 'group:' + groupCode,
        code: groupCode,
        label: meta.label || meta.Label || groupCode,
        icon: meta.icon || meta.Icon || '',
        appearance: meta.appearance || meta.Appearance || 'stealth',
        commands: []
      };
      placed.set(groupCode, entry);
      entries.push(entry);
    }
    entry.commands.push(command);
  }
  return entries;
}

export function exportModeOf(command) {
  const action = command?.builtInAction || command?.BuiltInAction;
  if (action === 'ExportSelected') return 'Selected';
  if (action === 'ExportAll') return 'All';
  if (action === 'ExportCurrentPage') return 'CurrentPage';
  if (action === 'ExportData') return 'All';
  return null;
}

export function getIconClass(builtInAction) {
  if (typeof builtInAction === 'object' && builtInAction !== null) {
    if (builtInAction.icon) return builtInAction.icon;
    builtInAction = builtInAction.builtInAction || builtInAction.code;
  }
  const map = {
    AddRow: 'fluent:add-16-regular',
    EditRow: 'fluent:edit-16-regular',
    OpenRecordView: 'fluent:open-16-regular',
    SaveData: 'fluent:save-16-regular',
    DeleteRow: 'fluent:delete-16-regular',
    Export: 'fluent:arrow-download-16-regular',
    ExportData: 'fluent:arrow-download-16-regular',
    ExportSelected: 'fluent:checkbox-checked-24-regular',
    ExportAll: 'fluent:database-search-24-regular',
    ExportCurrentPage: 'fluent:document-page-number-24-regular',
    Import: 'fluent:arrow-upload-16-regular',
    ImportData: 'fluent:arrow-upload-16-regular',
    ResetView: 'fluent:arrow-reset-16-regular'
  };
  return map[builtInAction] || 'fluent:apps-16-regular';
}
