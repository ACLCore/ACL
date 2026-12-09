import { createLinkAppendCommand } from '/_content/ACLPlugins.Core/vue-components/helpers/aclLinkAppendCommand.js';

export const { canExecute, execute, supportsStaging } = createLinkAppendCommand({

  noun: '用户组',
  unit: '个用户组',
  verb: '加入',
  parentNoun: '用户',
  existing: {
    entity: 'SysUserGroupMember',
    parentField: 'UserId',
    keyField: 'GroupId',
    viewCode: 'SysUserGroupMemberLink'
  },
  buildPayload: (userId, groupIds) => ({ userId, groupIds })
});
