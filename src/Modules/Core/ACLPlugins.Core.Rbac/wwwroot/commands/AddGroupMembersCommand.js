import { createLinkAppendCommand } from '/_content/ACLPlugins.Core/vue-components/helpers/aclLinkAppendCommand.js';

function fieldOf(row, name) {
  if (!row || !name) return '';
  const camel = name.charAt(0).toLowerCase() + name.slice(1);
  const pascal = name.charAt(0).toUpperCase() + name.slice(1);
  const value = row[name] ?? row[camel] ?? row[pascal];
  return value == null ? '' : String(value).trim();
}

// 已在组内的人仍出现在列表里，默认勾上且不能取消。候选人仍按所属组织过滤。
export const { canExecute, execute, supportsStaging } = createLinkAppendCommand({

  noun: '用户',
  unit: '人',
  parentNoun: '用户组',
  parameters: (groupId, context) => ({ groupId: groupId || '', orgId: fieldOf(context?.formData, 'OrgId') }),
  stageKeyField: 'UserId',
  existing: { entity: 'SysUserGroupMember', parentField: 'GroupId', keyField: 'UserId' },
  unsavedReady: (context) => fieldOf(context?.formData, 'OrgId') ? '' : '请先选择所属组织',
  buildPayload: (groupId, userIds) => ({ groupId, userIds })
});
