import { createLinkAppendCommand } from '/_content/ACLPlugins.Core/vue-components/helpers/aclLinkAppendCommand.js';

function stagedOrgCodes(context) {
  const data = context?.formData;
  const rows = data?.userOrgs || data?.UserOrgs || [];
  if (!Array.isArray(rows)) return '';
  return rows
    .map(r => r?.orgId ?? r?.OrgId ?? '')
    .map(s => String(s).trim())
    .filter(Boolean)
    .join(',');
}

// 已拥有的角色仍出现在列表里，默认勾上且不能取消。取消勾选不会删子表行。
export const { canExecute, execute, supportsStaging } = createLinkAppendCommand({
  noun: '角色',
  unit: '个角色',
  verb: '分配',
  parentNoun: '用户',
  parameters: (userId, context) => ({
    userId: userId || '',
    orgCodes: stagedOrgCodes(context)
  }),
  unsavedReady: (context) => stagedOrgCodes(context) ? '' : '请先在「所属组织」页签中添加所属组织',
  existing: { entity: 'SysUserOrgRole', parentField: 'UserId', keyField: 'RoleId' },
  buildPayload: (userId, roleIds) => ({ userId, roleIds })
});
