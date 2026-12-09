import { createLinkAppendCommand } from '/_content/ACLPlugins.Core/vue-components/helpers/aclLinkAppendCommand.js';

// SysUserOrg 存的是组织编码不是 Id，所以按 orgCode 勾选，比对时忽略大小写。
export const { canExecute, execute, supportsStaging } = createLinkAppendCommand({

  keyField: 'orgCode',
  noun: '组织',
  unit: '个组织',
  verb: '分配',
  parentNoun: '用户',
  existing: {
    entity: 'SysUserOrg',
    parentField: 'UserId',
    keyField: 'OrgId'
  },
  normalizeKey: (code) => String(code).trim().toLowerCase(),
  buildPayload: (userId, orgCodes) => ({ userId, orgCodes })
});
