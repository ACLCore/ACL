---
name: acl-plugin-lookup-picker
description: ACLPlugins 命令里多选物料、供应商、用户等目录行。必须用框架 createLinkAppendCommand（context.select）或 openSelectionDialog，禁止为每个实体再写一套选择弹窗。子表追加时已有行默认勾上并锁定勾选，取消勾选不会删除。
---

# 多选查找弹窗（公共）

物料、供应商、用户、点检项目，命令里打开的都是同一张 `vxe-table` 查找弹窗（`AclModalPicker.vue`）。不要再写 `SelectXxxDialog.vue`，不要手写 `<table>` 复选框。

## 用什么

| 层 | 文件 | 作用 |
|---|---|---|
| 命令 | `createLinkAppendCommand`（`aclLinkAppendCommand.js`） | 子表追加命令的整套骨架，命令 JS 首选入口（内部通过 `context.select` 调弹窗） |
| 打开 | `openSelectionDialog`（`aclDialogHost.js`） | 直接打开 `AclModalPicker.vue`，追加以外的场景才直接用 |
| 弹窗 | `AclModalPicker.vue` | 共享 `vxe-table` 选择弹窗；列与搜索项来自 `FieldDataSource<TResult>.BuildColumns(...)` |
| 字段控件 | `AclSelectionField.vue` / `AclSelectionInput.vue` | 表单与表格单元格内复用同一套 `FieldDataSource` 管道 |

表单/单元格字段上的单选或多选不要另做弹窗；`.Multiple()` / `.StoreAsDelimitedText(",")` 只适合把多个值写入**同一个字段**，一行一个外键的子表不要用它。

## 命令写法

后端子表从目录加入：`AddCommand<Handler>().RequireParent().BindDataSource<TSource>()`（或 `.BindDataSource("Key")`），不要 `AddCreateCommand`。数据源由后端命令绑定，命令 JS **不传** `lookupKey` 或 `hostRow`。

命令 JS 只声明差异，拉已有行、去重、暂存、提示、刷新由 `createLinkAppendCommand` 统一做：

```javascript
import { createLinkAppendCommand } from '/_content/ACLPlugins.Core/vue-components/helpers/aclLinkAppendCommand.js';

export const { canExecute, execute, supportsStaging } = createLinkAppendCommand({
  noun: '用户',                        // 「请先选择用户」「没有可添加的用户」
  unit: '人',                          // 「已添加 3 人」
  verb: '添加',                        // 分配角色 / 加入用户组时换成 分配 / 加入
  parentNoun: '用户组',                // 「请先在上方选中一个用户组」
  parameters: (parentId, context) => ({ groupId: parentId || '', orgId: context?.formData?.orgId || '' }),
  stageKeyField: 'UserId',             // 可选：启用编辑弹窗/主从页未保存时的本地暂存
  existing: { entity: 'SysUserGroupMember', parentField: 'GroupId', keyField: 'UserId' },
  unsavedReady: (context) => context?.formData?.orgId ? '' : '请先选择所属组织',
  buildPayload: (groupId, userIds) => ({ groupId, userIds })
});
```

- **`existing`**：声明后，已有行的键会自动同时进入 `initialKeys` 和 `lockedKeys`（默认勾上且锁定勾选）。取消勾选不会删除子表行；删行用子表自己的删除命令。提交前这些键会被去重，不会重复插入。
- **动态过滤参数**：用 `parameters: (parentId, context) => ({ ... })` 传给数据源的 `DefineParameters`。
- **非数字主键**：传 `keyField`（如组织用 `orgCode`）；要忽略大小写再传 `normalizeKey`。
- **未保存暂存模式**：当上下文提供 `stageRows` / `stagedKeys` 且配置了 `stageKeyField`（默认取 `existing.keyField`）时，不调后端、不要求主记录已保存，直接把选中行暂存到本地子表，随主记录一次保存；若未保存前必须先填某些主表字段，用 `unsavedReady(context)` 返回提示文案；若服务端过滤必须依赖已保存的 `parentId`，设 `stageNeedsParent: true`。

## 选人范围（RBAC）

角色加人（`SysUser`）与用户组加人（`UserGroup.Members`）共用 **`IUserPickScope`**，语义与 `UserAdminRowFilter` 一致：

| 操作人 | DataSource 候选 | 保存 |
|--------|-----------------|------|
| 平台管理员 | 不收窄 | 不做组织管理校验 |
| 组织管理员 | 仅可管用户 | `EnsureCanManageUserAsync` |
| 非组织管理员 | **不收窄**（禁止空 `IN ()`） | 仍走 `EnsureCanManageUserAsync` |

组织级用户组在选人范围之上再滤 `group.OrgId` 子树；平台级组（`OrgId` 空）不再叠组织过滤。不要为角色/用户组各写一套「能管哪些人」判断。

## 直接调用 `openSelectionDialog`

追加以外的场景（弹窗只是选一次、结果不写子表）才直接用 `openSelectionDialog`：

```javascript
import { openSelectionDialog } from '/_content/ACLPlugins.Core/vue-components/helpers/aclDialogHost.js';

const result = await openSelectionDialog({
  sourceKey: 'SysUser',
  parameters: { ... },
  initialKeys: [...],
  lockedKeys: [...],
  multiple: true
}, context);
// 取消返回 null；确认返回 { items: [{ value, display, data }] }
```

`initialKeys` 在每一页数据加载后按数据源 `ValueField`（雪花 Id 用字符串）勾上当前页匹配行；`lockedKeys` 禁止取消勾选。只有确定结果就是「这一组勾选」、取消也会写回时，才单独传 `initialKeys` 而不传 `lockedKeys`。

## 列与搜索项

弹窗标题、列定义和搜索项统一来自绑定的 `FieldDataSource<TResult>`（`Title`、`BuildColumns(DataSourceColumns<TResult>)`、`BuildSearchFields(QueryFields<TResult>)`）。需要增减列时改数据源的 `BuildColumns`，不要在业务弹窗里写死列（完整写法见 `acl-plugin-lookup-ui`）。

## 禁止

- 为一种实体复制一份选择弹窗或自绘表格
- 多选确认后把多个 Id 用逗号写进一个 `long` 外键
- 改 `AclModalPicker.vue` 的勾选逻辑来服务某一个业务
- 子表追加时只勾上已有行、却允许取消勾选
- 在命令 JS 里自己写翻页拉已有行的循环、自己拼 `added` / `rejected` 提示：那是 `createLinkAppendCommand` 的活

## 参考

| 场景 | 文件 |
|------|------|
| 按 Id 追加、已有行锁定 | `src/Modules/Core/ACLPlugins.Core.Rbac/wwwroot/commands/AddRoleUsersCommand.js` |
| 参数过滤 + 已有行锁定 + 未保存暂存 | `src/Modules/Core/ACLPlugins.Core.Rbac/wwwroot/commands/AddGroupMembersCommand.js` |
| 主键不是 Id、忽略大小写 | `src/Modules/Core/ACLPlugins.Core.Users/wwwroot/commands/AddUserOrgsCommand.js` |
