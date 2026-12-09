const tr = (s, ...args) => (window.AclI18n && window.AclI18n.t) ? window.AclI18n.t(s, ...args) : s;

/** Existing PageViewConfig command/column schema, shared by both definition lists. */
export function definitionListConfig(page, bindings, kind, title, columns, extras) {
  const keys = kind === 'models' ? ['Add', 'Edit', 'Delete'] : ['AddField', 'EditField', 'DeleteField'];
  const actions = ['AddRow', 'EditRow', 'DeleteRow'];
  const commands = [];
  keys.forEach((key, index) => {
    if (!page.can(key)) return;
    const binding = bindings[key];
    if (!binding) throw new Error(`页面动作 ${key} 缺少命令声明`);
    commands.push({ code: key, label: tr(binding.label), icon: binding.icon, builtInAction: actions[index] });
  });
  if (commands.length) commands.splice(Math.min(2, commands.length), 0,
    { code: 'SaveData', label: tr('保存'), builtInAction: 'SaveData' });
  for (const key of extras) {
    if (!page.can(key)) continue;
    const binding = bindings[key];
    if (!binding) throw new Error(`页面动作 ${key} 缺少命令声明`);
    commands.push({ code: key, label: tr(binding.label), icon: binding.icon });
  }
  return { domainName: title, entityName: 'ContentTypes', editMode: 0,
    isServerPaging: false, isServerSort: false, listProperties: columns, commands };
}
