import { createLinkAppendCommand } from '/_content/ACLPlugins.Core/vue-components/helpers/aclLinkAppendCommand.js';

export const { canExecute, execute, supportsStaging } = createLinkAppendCommand({
  keyField: 'orgCode',
  noun: '组织节点', unit: '个节点', parentNoun: '用户组',
  stageKeyField: 'NodeCode', stageNeedsParent: true,
  parameters: (groupId) => ({ groupId }),
  existing: { entity: 'SysUserGroupScope', parentField: 'GroupId', keyField: 'NodeCode' },
  buildPayload: (groupId, nodeCodes) => ({ groupId, nodeCodes })
});
