import { modelPayload, fieldPayload } from './contentTypesFields.js';

/** 模型定义页业务事件。权限键可直接在 ContentTypesPage.cs 找到对应 Handler。 */
export function createContentTypesActions(view, page) {
  async function save(kind, changes, payload) {
    const keys = kind === 'models' ? ['Add', 'Edit', 'Delete'] : ['AddField', 'EditField', 'DeleteField'];
    const operations = ['inserts', 'updates', 'deletes'];
    const body = { kind };
    operations.forEach((operation, index) => {
      const rows = changes[operation];
      if (rows.length && !page.can(keys[index])) throw new Error('无权限');
      body[operation] = rows.map(row => operation === 'deletes'
        ? (kind === 'models' ? { name: row.name } : { partName: row.partName, fieldName: row.name })
        : payload(row));
    });
    if (!view.saveCommand) throw new Error('模型定义保存命令未加载');
    await view.$command(view.saveCommand, body);
    await view.reload(view.selectedKey);
  }
  return {
    createGroup(parentCode) {
      return page.execute('AddGroup', { parentCode: parentCode || '' });
    },
    renameGroup() {
      const node = view.selected;
      if (!node || node.kind !== 'group') return;
      return page.execute('EditGroup', {
        code: node.code,
        name: node.title,
        parentCode: node.parentCode || ''
      });
    },
    async removeGroup() {
      const node = view.selected;
      if (!node || node.kind !== 'group') return;
      const ok = await view.$dialog.confirm('删除分组', `删除分组「${node.title}」？组里没有模型、也没有子分组才能删。`);
      if (!ok) return;
      try {
        await page.execute('DeleteGroup', { code: node.code });
        view.$toast.success('已完成');
        await view.reload(node.parentKey);
      } catch (err) {
        view.$toast.error(err.message || '删除失败');
      }
    },
    saveModels(changes) { return save('models', changes, modelPayload); },
    saveFields(changes) { return save('fields', changes, fieldPayload); },
    configureField() {
      const row = view.currentField;
      if (!row || !view.selected) {
        view.$toast.warning('请先选择要设置的字段');
        return;
      }
      if (row.isNew) {
        view.$toast.warning('先填写编码和名称，保存后再设置枚举或引用。');
        return;
      }
      return page.execute('ConfigureField', {
        typeName: view.selected.typeName,
        partName: row.partName,
        fieldName: row.name
      });
    }
  };
}
