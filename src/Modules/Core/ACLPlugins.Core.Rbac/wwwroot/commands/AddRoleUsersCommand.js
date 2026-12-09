import { createLinkAppendCommand } from '/_content/ACLPlugins.Core/vue-components/helpers/aclLinkAppendCommand.js';

// 已拥有该角色的人仍出现在列表里，默认勾上且不能取消。
export const { canExecute, execute } = createLinkAppendCommand({

  noun: '用户',
  unit: '人',
  verb: '添加',
  parentNoun: '角色',
  parameters: (roleId) => ({ roleId }),
  existing: { entity: 'SysUserOrgRole', parentField: 'RoleId', keyField: 'UserId' },
  buildPayload: (roleId, userIds) => ({ roleId, userIds })
});
