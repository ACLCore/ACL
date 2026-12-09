import { createLinkAppendCommand } from '/_content/ACLPlugins.Core/vue-components/helpers/aclLinkAppendCommand.js';

function fieldOf(row, name) {
  if (!row || !name) return '';
  const camel = name.charAt(0).toLowerCase() + name.slice(1);
  const pascal = name.charAt(0).toUpperCase() + name.slice(1);
  const value = row[name] ?? row[camel] ?? row[pascal];
  return value == null ? '' : String(value).trim();
}

// 候选角色由 UserGroup.Roles 在服务端按操作人权限过滤并排除已分配的，这里不用再拉已有行。
export const { canExecute, execute, supportsStaging } = createLinkAppendCommand({

  noun: '角色',
  unit: '个角色',
  verb: '分配',
  parentNoun: '用户组',
  parameters: (groupId, context) => ({ groupId: groupId || '', orgId: fieldOf(context?.formData, 'OrgId') }),
  stageKeyField: 'RoleId',
  unsavedReady: (context) => fieldOf(context?.formData, 'OrgId') ? '' : '请先选择所属组织',
  buildPayload: (groupId, roleIds) => ({ groupId, roleIds })
});
