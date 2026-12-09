---
name: acl-plugin-dialog-commands
description: ACLPlugins 弹窗与命令开发规范。覆盖 Blazor / Vue / React / JS 命令各栈的 Toast、Confirm、弹窗与 executeCommand / dispatchCommand 用法。实体 CRUD 用 Vue EntityFormModal；自定义 Blazor 弹窗用 FluentUI v5（<FluentDialogBody> + IDialogService）+ ICommandHandler。开发工具栏命令、权限弹窗、HostUIBridge、或选型弹窗时必须遵循。
---

# ACLPlugins 弹窗与命令规范

## 选型（先判断，再写代码）

| 场景 | 做法 | 不要 |
|------|------|------|
| 实体新增/编辑（`SetEditMode(Dialog)` + 本页 `OnDetails`） | 框架自带 `EntityFormModal.vue`，保存 `executeCommand('EntityCrud')` | 手写表单弹窗 |
| 子表从维护/目录选行加入（物料、供应商、用户） | `AddCommand<Handler>().RequireParent().BindDataSource<TSource>()` + `createLinkAppendCommand`，完整用法见 `acl-plugin-lookup-picker` | `AddCreateCommand`（那是插空行）；每种实体各写一个选择弹窗；改 `AddRow` |
| 另一个按钮打开审核壳 / 卡片 | `CommandResult.Open`，见 `acl-plugin-viewcode-part` | 改列表 `SetEditMode` 去顶替新增/修改 |
| 简单确认/提示 | 见下方「各栈 API 对照」 | 新建 Blazor 弹窗 |
| 复杂自定义 UI（权限树、多步向导等） | Blazor FluentUI v5 弹窗（`<FluentDialogBody>` + `IDialogService`）+ 打开方式见各栈 | JS 手搓 `fluent-dialog` |
| Blazor 页面内打开弹窗 | `@inject IDialogService` → `ShowDialogAsync<T>` | 绕 JS 桥接 |

---

## 各前端框架使用指南

### 0. 实体列表页（PageView，框架渲染为 Vue）

与具体前端栈无关：列表、查询、工具栏由 `AclPageRenderer.vue` 渲染。

| 能力 | 用法 |
|------|------|
| 新增/编辑表单 | 自动 `EntityFormModal`，**无需插件写弹窗** |
| 保存 | 弹窗内 `executeCommand('EntityCrud', payload)` |
| 工具栏自定义命令 | `WithCommandJs(".../XxxCommand.js")` → `executeCommand` |
| 打开 Blazor 弹窗 | 命令 JS：`await HostUI.dispatchCommand('GrantPermissions', { roleId, roleName })`（**禁止** `executeCommand` HTTP） |

---

### 1. Blazor 页面（`.razor`，**推荐写弹窗的栈**）

**注册方式**

- 插件内 `@page "/your-route"`（如 `SystemSettingsPage.razor`、`InboxPage.razor`、`MenuBuilder.razor`）
- `AppResources`：`PageType = PageType.BlazorPage`，`Path = "/your-route"`（与 `@page` 一致）

**可直接 `@inject`（Host 电路内，无需 JS）**

| 服务 | 用途 |
|------|------|
| `IDialogService` | 打开 FluentUI v5 弹窗（`ShowDialogAsync<T>(options => ...)`） |
| `IAppNotificationService` | Toast、Confirm、MessageBox |
| `ICommandDispatcher` | 调用已注册的 `ICommandHandler`（与 JS 同一条管道） |

**打开自定义弹窗（页面内，首选，FluentUI v5）**

```razor
@inject IDialogService DialogService

var model = new ComposeMessageModel();
var result = await DialogService.ShowDialogAsync<ComposeMessageDialog>(options =>
{
    options.Header.Title = "写站内信";
    options.Header.CloseAction.Visible = true;
    options.Header.CloseAction.Title = "关闭";
    options.Footer.PrimaryAction.Label = "发送";
    options.Footer.SecondaryAction.Label = "取消";
    options.Width = "640px";
    options.Modal = true;
    options.Parameters = new Dictionary<string, object?> { ["Content"] = model };
});
if (result.Cancelled) return;
var filled = result.Value as ComposeMessageModel ?? model;
```

参考：`InboxPage.razor` + `ComposeMessageDialog.razor`

**通过命令打开（与 Vue/React 共用 Handler）**

```razor
@inject ICommandDispatcher CommandDispatcher

var result = await CommandDispatcher.DispatchAsync(
    "GrantPermissions",
    """{"roleId":1,"roleName":"管理员"}""");
```

**提示/确认**

```razor
@inject IAppNotificationService Notify

Notify.ShowSuccess("保存成功");
var ok = await Notify.ConfirmAsync("确认", "确定删除？");
```

**插件 Blazor 文件位置**

- 推荐：插件项目内任意目录（如 `Pages/`、`Pages/Inbox/`）
- 也可：`wwwroot/*.razor`，需 `@page` + 程序集被 `AddAdditionalAssemblies` 扫描

---

### 2. Vue 自定义页面（`PageType.VuePage`）

**注册**：`Path = "StationSwitch"`（无扩展名）→ 物理文件 `wwwroot/StationSwitch.vue`  
**路由**：`/ext/{PluginName}/StationSwitch` → `VueContainer` → `loadVuePlugin`

**自动注入（`acl-host-ui.js`）**

| 属性 | 等价 |
|------|------|
| `this.$toast` | Toast |
| `this.$dialog.confirm` / `alert` | 确认/提示 |
| `this.$command(name, payload)` | `HostUI.executeCommand`（HTTP，无弹窗） |
| `this.$dispatchCommand(name, payload)` | `HostUI.dispatchCommand`（Blazor 电路，弹窗） |
| `this.$importDialog(entity, options)` | 打开 `AclImportModal`（Excel 导入，HTTP 无 Blazor） |
| `this.$host` | 完整 `AclHostUi.createApi()` |

**打开 Blazor 弹窗**

```javascript
this.$dispatchCommand('GrantPermissions', { roleId, roleName });
```

**Vue 业务弹窗（非 Blazor）**

```javascript
import { openComponentDialog } from '/_content/ACLPlugins.Core/vue-components/helpers/aclDialogHost.js';
await openComponentDialog('/_content/MyPlugin/dialogs/MyDialog.vue', { foo: 1 }, context);
```

---

### 3. React 自定义页面（`PageType.ReactPage`，示意）

> 当前 `src/Modules/` 中无现存 `.jsx` 页面，以下为容器约定示意。

**注册**：`Path = "MyBoardReact"` → `wwwroot/MyBoardReact.jsx`  
**路由**：`/ext/{PluginName}/MyBoardReact` → `ReactContainer` → `loadReactPlugin`

**自动注入 props（与 Vue 命名对齐）**

```jsx
export default function MyPage({ $toast, $dialog, $command, $dispatchCommand, $importDialog, host }) {
  await $dialog.confirm('确认', '继续？');
  $dispatchCommand('GrantPermissions', { roleId, roleName });
  $importDialog('Supplier', { domainName: '供应商' });
}
```

| prop | 用途 |
|------|------|
| `$toast` | Toast |
| `$dialog` | confirm / alert |
| `$command` | HTTP 命令（保存等） |
| `$dispatchCommand` | Blazor 弹窗命令 |
| `$importDialog` | Excel 导入弹窗（`AclImportModal`，HTTP 流程） |
| `host` | 完整 API（含 `navigateTo`、`openTab`） |

---

### 4. JS 工具栏命令（`WithCommandJs`）

用于实体页工具栏，与 Vue/React 页面无关。

```javascript
export function canExecute(context) {
  return !!context.currentRow;
}

export async function execute(context) {
  const row = context.currentRow || context.selectedRows?.[0];
  window.HostUI.dispatchCommand('GrantPermissions', {
    roleId: String(row.id ?? row.Id),
    roleName: row.roleName || row.RoleName
  });
}
```

---

## 自定义 Blazor 弹窗（插件开发三步）

### 1. 弹窗内容（FluentUI v5）

```razor
<FluentDialogBody>
    @* 弹窗表单内容 *@
</FluentDialogBody>

@code {
    [Parameter] public YourDialogModel Content { get; set; } = default!;
    [CascadingParameter] public IDialogInstance? DialogInstance { get; set; }
}
```

可通过 `DialogInstance?.Options?.Footer?.PrimaryAction` 动态控制按钮禁用态。样式：`YourDialog.razor.css`（scoped），**不要**手写 `{AssemblyName}.styles.css`。

### 2. 命令处理器

```csharp
[Command(Label = "...", PermissionCode = "...")]
public sealed class YourHandler : ICommandHandler
{
    private readonly IDialogService _dialog; // Shell 内由 BridgeHostScoped 解析 Host 实例

    public async Task<object?> HandleAsync(string payloadJson) { ... }
}
```

注册：`services.AddCommandHandler<YourHandler>();`  
命令名 = 类名去掉 `Handler`（`GrantPermissionsHandler` → `GrantPermissions`）。

### 3. 调用方

- **Blazor 页**：`IDialogService` 直接打开，或 `ICommandDispatcher`
- **Vue / React / JS**：`HostUI.dispatchCommand` / `$dispatchCommand`（**禁止**走 HTTP `executeCommand` / `$command` 打开 Blazor 弹窗）

**禁止**为单个弹窗在 `HostUIBridge` 增加 `ShowXxxDialog`。

---

## 各栈能力对照表

| 能力 | Blazor 页面 | Vue 页面/命令 | React 页面 | JS 命令 |
|------|-------------|---------------|------------|---------|
| Toast | `IAppNotificationService` | `$toast` | `$toast` | `HostUI.showSuccess` 等 |
| 确认框 | `IAppNotificationService.ConfirmAsync` | `$dialog.confirm` | `$dialog.confirm` | `HostUI.confirmAsync` |
| 实体表单弹窗 | 用实体 Vue 页 | 内置 `EntityFormModal` | 用实体 Vue 页 | — |
| 自定义 Blazor 弹窗 | `IDialogService` **或** `ICommandDispatcher` | `$dispatchCommand` | `$dispatchCommand` | `HostUI.dispatchCommand` |
| Vue 组件弹窗 | — | `openComponentDialog`；多选目录用 `openSelectionDialog` / `createLinkAppendCommand`（`context.select`） | — | `openSelectionDialog` / `createLinkAppendCommand`（`context.select`） |

---

## 基础设施（公共层已有）

- `HostUI` / `AclHostUi`（`acl-host-ui.js`）
- `ShellHostCommandServiceProvider`：Host + Shell 命令合并
- `BridgeHostScoped<IDialogService>`：Shell Handler 使用 Host Fluent 弹窗外壳
- `ForwardShellScoped<T>`：Host 注入插件契约，**不是**每个弹窗一个接口

## 反模式

- 在 Core 为单个业务弹窗定义 `IXxxDialogService`
- 在 `hostui-bridge.js` 为每个弹窗加专用方法
- 命令 JS 里手拼 `fluent-dialog` HTML
- 多选物料 / 供应商 / 用户时复制一套选择弹窗。用 `openSelectionDialog` / `createLinkAppendCommand`（`acl-plugin-lookup-picker`）
- Shell 单独 `AddFluentUIComponents`

## 参考实现

| 场景 | 文件 |
|------|------|
| Blazor 页内弹窗 | `InboxPage.razor` + `ComposeMessageDialog.razor` |
| JS 命令 → Blazor 弹窗 | `GrantPermissionsHandler` + `GrantPermissionsCommand.js` |
| 多选目录加入子表 | `createLinkAppendCommand` / `openSelectionDialog`；`AddRoleUsersCommand.js` |
| Vue 自定义页 | `StationSwitch.vue`、`ContentTypes.vue` |
| React 自定义页 | 示意（当前 `src/Modules/` 无 `.jsx` 页面，容器见 `ReactContainer`） |
| Blazor 自定义页 | `SystemSettingsPage.razor`、`MenuBuilder.razor`、`InboxPage.razor` |

## 相关 skill

- 多选查找弹窗（物料 / 供应商 / 用户）：`acl-plugin-lookup-picker`
- 自定义页面路由与注册：`acl-plugin-ui-dev`
- CSS Token：`acl-css-token-conventions`
