---
name: acl-plugin-ui-dev
description: ACLPlugins 自定义前端页面开发规范（Blazor / Vue / React）。定义 /ext 路由、AppResource 注册、各栈 HostUI 用法与 wwwroot 约定。新建 Vue/React/Blazor 定制页、ExtensionHost 容器、或插件菜单页时必须遵循。
---

# ACLPlugins 自定义界面开发指南

本技能定义插件自定义 UI 的标准架构。弹窗与命令的详细用法见 **`acl-plugin-dialog-commands`** skill。

## 1. 架构概览

ACLPlugins 支持多种页面类型，统一经菜单进入：

| PageType | 容器 | 物理文件 | 典型路由 |
|----------|------|----------|----------|
| `BlazorPage`（默认） | Blazor 路由 | 插件内 `.razor`，`@page "/xxx"` | `/menu-builder`、`/system/settings` |
| `VuePage` | `VueContainer` | `wwwroot/{Path}.vue` | `/ext/{PluginName}/{Path}` |
| `ReactPage` | `ReactContainer` | `wwwroot/{Path}.jsx` | `/ext/{PluginName}/{Path}` |
| `IFrame` | iframe | 外部 URL | `Path` 为 URL |
| 实体 PageView | `AclPageRenderer.vue` | 无单独文件（元数据驱动） | `/view/{EntityName}`（或 `/view/{Module}/{EntityName}`） |

- **逻辑路由**：Vue/React 无扩展名 URL：`/ext/{PluginName}/{ResourcePath}`
- **统一入口**：`ExtensionHost.razor` 解析 URL 并选择容器
- **静态资源**：插件自己的 `/_content/{AssemblyName}/...`；框架 Vue/JS 走 `/_content/ACLPlugins.Core/...`（静态资源位于 `ACLPlugins.UI.Web`）
- **工程引用**：自定义 Blazor 页要用框架组件（`AclTable`、宿主挂载等）时，插件 csproj 必须引用 `ACLPlugins.UI.Web`（`Core` 已是普通类库，不含 Razor/FluentUI）

## 2. Blazor 页面

### 注册

```csharp
new AppResource
{
    Code = "MenuBuilder",
    Name = "菜单配置中心",
    Path = "/menu-builder",           // 与 @page 一致
    PageType = PageType.BlazorPage,
    MenuIcon = "fluent:navigation-24-regular"
}
```

### 页面文件

```razor
@page "/menu-builder"
@inject IDialogService DialogService
@inject IAppNotificationService AppNotificationService
```

- 文件放在插件项目内（`Pages/` 等）
- 也可放 `wwwroot/*.razor`（需 `@page`）

### HostUI / 弹窗

Blazor **不经过 JS**，直接注入：

- `IDialogService` — 打开弹窗
- `IAppNotificationService` — Toast / Confirm
- `ICommandDispatcher` — 与 Vue/React 共用命令处理器

详见 `acl-plugin-dialog-commands` →「Blazor 页面」章节。

Blazor 自定义页要自己摆表格：用 `AclTable`，见 **`acl-plugin-acltable-blazor`**。

### 数据与权限

- 数据经注入的业务服务接口或命令读写，作用域规则见 `acl-plugin-db-crud` §4.1。
- 权限结果用三态：`bool? _authorized`，查询中为 `null`，只在 `false` 时显示无权访问。`OnInitializedAsync` 的第一个 `await` 之前 Blazor 已经渲染过一次，二态写法会先闪一下「无权访问」。参考 `MenuBuilder.razor`、`PluginManagerPage.razor`（`_checked`）。

**参考**：`SystemSettingsPage.razor`、`MenuBuilder.razor`、`InboxPage.razor`

## 3. Vue 页面

### 三步

1. 创建 `wwwroot/StationSwitch.vue`
2. `AppResource`：`PageType = PageType.VuePage`，`Path = "StationSwitch"`（**无** `.vue`）
3. 访问 `/ext/ACLPlugins.Plant/StationSwitch`

### HostUI（自动注入）

挂载时 `acl-host-ui.js` 注入：`$toast`、`$dialog`、`$command`（HTTP）、`$dispatchCommand`（电路弹窗）、`$can`、`$host`

```javascript
this.$dispatchCommand('GrantPermissions', { roleId, roleName });
```

### 按钮权限

自定义页的按钮只写在 `AppResource.CustomActions`。扫描进授权树，码是 `CMD.{模块}.{资源}.{Key}`。打开 `/ext/...` 时宿主用 `PageActionAccess` 算出当前用户持有的 Key，放进挂载参数 `actions`。

页面显示按钮只用 `$can('Add')`。React 用 props 上的 `$can`。一个按钮一个命令，`[Command(PermissionCode = …)]` 写死那一条码，和 `CustomActions` 的 Key 对应。不要在一个处理程序里按载荷换权限码。

不要在页面里再请求一份按钮清单，不要自己拼权限码，也不要用一个 Manage 罩住多个按钮。`View` 是进入页面，其余每个按钮一个 Key。同一中文名如果是不同操作，Key 必须分开。

### 子目录

`Path = "Supplier/Dashboard"` → `wwwroot/Supplier/Dashboard.vue`

**参考**：`src/Modules/ACLPlugins.Plant/wwwroot/StationSwitch.vue`

## 4. React 页面（示意）

> 当前 `src/Modules/` 中无现存 `.jsx` 页面，以下为容器约定示意。

### 三步

1. 创建 `wwwroot/MyBoardReact.jsx`
2. `AppResource`：`PageType = PageType.ReactPage`，`Path = "MyBoardReact"`
3. 访问 `/ext/{PluginName}/MyBoardReact`

### 组件约定

```jsx
export default function MyPage({ $toast, $dialog, $command, host }) {
  // 与 Vue 同名 API
}
```

挂载：`ReactContainer` → `loadReactPlugin`（`acl-plugin-mount.js`）

### Excel 导入（React / Vue 定制页）

实体 PageView 由 `AclImportModal.vue` + REST 完成；**React/Vue 定制页**复用同一弹窗：

```jsx
// React：$importDialog 已自动注入
$importDialog('Supplier', {
  domainName: '供应商',          // 可选，弹窗标题
  onRefresh: () => loadList()   // 可选，导入完成后回调
});
```

```javascript
// Vue 定制页
this.$importDialog('Supplier', { onRefresh: () => this.loadData() });

// 或全局
await window.aclOpenImportModal('Supplier', { domainName: '供应商' });
```

底层 API（需自建 UI 时）：

| 接口 | 说明 |
|------|------|
| `GET /api/data/{entity}/import-template` | 下载模板 |
| `POST /api/data/{entity}/import-preview` | FormData: `file` → 预校验 |
| `POST /api/data/{entity}/import` | FormData: `file` + 可选 `validRowIndexes`（JSON 数组，仅导入预览有效行） |
| `POST /api/data/{entity}/export-failed` | JSON: `{ failedRows: [...] }` |

权限：`Import` 或 `Add`。多 Sheet / 子表定制导入勿用通用接口，见 `AddCommand<THandler>`。

## 5. 实体 PageView（非自定义页）

- `PageView<T>` → 列表由 **Vue** `AclPageRenderer` 渲染
- 弹窗新增/编辑：`SetEditMode(Dialog)` + 本页 `OnDetails` → `EntityFormModal`（无需手写）
- 工具栏命令：`WithCommandJs` + `executeCommand`

与 Blazor/Vue/React 自定义页并列存在，按场景选型即可。

## 6. 红线规则

- `AppResource.Path` **禁止**写 `.vue` / `.jsx` / `.html`
- 自定义前端文件只放插件 `wwwroot`（Blazor `.razor` 除外，可在项目任意目录）
- 废弃 `MenuPath` / `ViewPath`，用 `Path` + `PageType`
- 插件程序集名与 `/_content/{AssemblyName}` 一致（如 `ACLPlugins.SupplierManager`）

## 7. 样式规范

**编写 CSS，或在 Blazor / Vue / React 里写 `fluent-*` 之前，读 `acl-css-token-conventions`。**

- 使用 `var(--acl-color-*)`，禁止硬编码颜色
- 复用样式用 `.acl-` 前缀类

## 8. 多语言约定

- **单源 PO 词典**：插件后端、Blazor 与 Vue/JS 共用插件目录下的 `Localization/en-US.po`（中文原文作 `msgid`，支持 `{0}` 占位符），不要在前端另建 `locales/*.json`。
- **Vue / JS 调用**：`acl-host-ui.js` 提供全局 `window.AclI18n.t(key, ...args)`，`injectVueApp` 已将其注入为 `this.t` / `t()`，挂载前由 `acl-plugin-mount.js` 自动按插件加载 `/api/i18n/catalog?plugin={AssemblyName}`。
- **Blazor 调用**：直接使用 `@UiText.T("中文原文")`；语言切换通过跳 `/culture/set?culture=en-US&redirectUri=...` 写标准 Cookie 并刷新电路。

## 9. 相关 skill

| Skill | 内容 |
|-------|------|
| `acl-plugin-dialog-commands` | 各栈 Toast / 弹窗 / executeCommand 完整对照 |
| `acl-plugin-acltable-blazor` | Blazor 自定义页用 `AclTable.razor` |
| `acl-css-token-conventions` | 颜色与间距 Token、`fluent-*` 标签、appearance、polyfill |
| `acl-plugin-entity-module` | PageView 实体页开发 |
