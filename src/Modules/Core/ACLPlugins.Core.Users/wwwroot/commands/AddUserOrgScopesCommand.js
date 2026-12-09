import { createLinkAppendCommand } from '/_content/ACLPlugins.Core/vue-components/helpers/aclLinkAppendCommand.js';

export const { canExecute, execute, supportsStaging } = createLinkAppendCommand({
  keyField: 'orgCode',
  noun: '组织节点', unit: '个节点', parentNoun: '组织授权',
  stageKeyField: 'NodeCode', stageNeedsParent: true,
  parameters: (userOrgId) => ({ userOrgId }),
  existing: { entity: 'SysUserOrgScope', parentField: 'UserOrgId', keyField: 'NodeCode' },
  buildPayload: (userOrgId, nodeCodes) => ({ userOrgId, nodeCodes })
});
