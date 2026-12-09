---
title: 命令与弹窗
description: EntityFormModal / AclModalPicker 与 Blazor、Vue、React 自定义弹窗对照。
outline: [2, 3]
---

# 命令与弹窗

弹窗分两类：

1. **元数据驱动弹窗**：实体新增/修改表单、目录单选/多选查找、Excel 导入预览。由 `PageView<T>` 与 `DataSource<T>` 驱动，框架公共组件直接渲染。不用写前端弹窗文件。
2. **自定义弹窗（Blazor / Vue / React）**：权限树勾选、排程向导、画板这类超出标准表单的交互。按栈写组件，再用统一的 `HostUI` 桥在任意栈里唤起。

## 1. 弹窗选型总览

| 弹窗场景 | 驱动方式 | 渲染组件 / 接口 | 是否需要手写弹窗组件 |
|---|---|---|---|
| **实体新增 / 编辑弹窗** | `PageView<T>` 元数据 | `View.SetEditMode(EditMode.Dialog)` → 框架 `EntityFormModal.vue` | 否（直接读 `OnDetails` 与 `BindChildProperty`） |
| **外键 / 目录多选查找弹窗** | `DataSource<T>` 元数据 | `createLinkAppendCommand` / `openSelectionDialog` → 框架 `AclModalPicker.vue` | 否（列与搜索项来自 `FieldDataSource.BuildColumns` / `BuildSearchFields`） |
| **Excel 导入预览弹窗** | `PageView<T>` 元数据 | 工具栏导入命令或 `$importDialog(entity)` → 框架 `AclImportModal.vue` | 否 |
| **简单确认 / 提示框** | 宿主公共桥 | `IAppNotificationService.ConfirmAsync` / `$dialog.confirm` / `HostUI.confirmAsync` | 否 |
| **自定义 Blazor 弹窗** | 自定义组件 | 使用 `<FluentDialogBody>` + `[CascadingParameter] IDialogInstance`，经 `IDialogService` 或 `HostUI.dispatchCommand` 打开 | 是（`.razor`） |
| **自定义 Vue 弹窗** | 自定义组件 | 写 `.vue`，经 `openComponentDialog(url, props, context)` 动态挂载 | 是（`wwwroot/*.vue`） |
| **自定义 React 弹窗** | 自定义组件 | 在 `ReactPage`（`.jsx`）里渲染弹窗，或调 `$dispatchCommand` / `$dialog` | 是（`wwwroot/*.jsx`） |

## 2. 元数据驱动弹窗（`PageView` 零前端代码）

### 实体表单弹窗（`EntityFormModal`）

在 `PageView<T>.OnGlobal()` 里写 `View.SetEditMode(EditMode.Dialog)`。点工具栏「新增」或「修改」，框架打开 `EntityFormModal`：

```csharp
public class BookPageView : PageView<Book>
{
    protected override void OnGlobal()
    {
        View.DomainName("图书");
        View.SetEditMode(EditMode.Dialog);
        View.BindChildProperty(p => p.Copies).Header("馆藏复本");
    }

    protected override void OnDetails()
    {
        View.BindProperty(p => p.Code).Header("索书号").Required();
        View.BindProperty(p => p.Name).Header("书名").Required();
    }
}
```

- **上半区主表表单**：`EntityFormBody` 按 `OnDetails()` 的字段、分组、必填、选择器渲染。
- **下半区子表表格**：`OnGlobal()` 声明了 `BindChildProperty` 时，弹窗下半区按页签挂可编辑的 `AclTable` 子表。
- **同管道保存**：点弹窗「保存」，主表字段与弹窗内子表增删改经 `executeCommand('EntityCrud', payload)` 一次提交到数据操作。

### 目录单选与多选查找弹窗（`AclModalPicker`）

- **表单/单元格内选择**：字段绑 `.BindDataSource<BookDataSource>().AsLookup()` 后，点输入框右侧查找图标，自动打开 `AclModalPicker`。
- **子表工具栏批量选行追加**：子表工具栏声明 `AddCommand<THandler>().RequireParent().BindDataSource<TSource>()`，前端命令脚本调 `createLinkAppendCommand` 或 `openSelectionDialog`，复用同一个 `AclModalPicker`。已有子表记录默认勾选并锁定，避免重复添加。

## 3. 自定义弹窗：Blazor / Vue / React 三栈实现

### 方式一：自定义 Blazor 弹窗（跨栈通用，推荐）

Blazor 弹窗跑在宿主页面会话里，能直接注入后端服务。它能在 Blazor 页打开，也能从实体页工具栏、Vue 页或 React 页用命令名唤起。

**第一步：写弹窗组件（`BookLoanDialog.razor`）**

```razor
<FluentDialogBody>
    <div class="loan-dialog-body">
        <p>图书：@Content.BookName</p>
    </div>
</FluentDialogBody>

@code {
    [Parameter]
    public BookLoanDialogModel Content { get; set; } = default!;

    [CascadingParameter]
    public IDialogInstance? DialogInstance { get; set; }

    private async Task ConfirmAsync()
    {
        if (DialogInstance != null)
            await DialogInstance.CloseAsync(Content);
    }
}
```

**第二步：写命令处理器（`OpenBookLoanHandler.cs`）**

```csharp
[Command(Label = "借阅登记", PermissionCode = "CMD.Library.Book.Save")]
public sealed class OpenBookLoanHandler : ViewCommandHandler<BookLoanDialogModel, CommandResult>
{
    private readonly IDialogService _dialog;

    public OpenBookLoanHandler(IDialogService dialog)
    {
        _dialog = dialog;
    }

    protected override async Task<CommandResult> ExecuteCoreAsync(BookLoanDialogModel? model, ViewCommandArgs args)
    {
        model ??= new BookLoanDialogModel();
        var result = await _dialog.ShowDialogAsync<BookLoanDialog>(options =>
        {
            options.Header.Title = "借阅登记";
            options.Width = "560px";
            options.Parameters = new Dictionary<string, object?> { ["Content"] = model };
        });
        return result.Cancelled ? CommandResult.Ok() : CommandResult.Refresh("登记完成。");
    }
}
```

`ViewCommandHandler` 内部已用 `AclJsonDefaults.Options`（含 `LongToStringConverter` 与 `AllowReadingFromString`）反序列化 `model`。前端传来的字符串雪花主键，能无损绑到 `long` 属性。

**第三步：从任意前端栈唤起**

- **在 Blazor 页面内**：直接 `@inject IDialogService DialogService` 调 `ShowDialogAsync<BookLoanDialog>`，或 `@inject ICommandDispatcher` 调 `DispatchAsync("OpenBookLoan", json)`。
- **在实体页 JS 命令中**：`await window.HostUI.dispatchCommand('OpenBookLoan', { bookId, bookName })`。打开 Blazor 弹窗必须用 `dispatchCommand` 走前端命令通道，不能用 `executeCommand` HTTP。
- **在自定义 Vue 页面中**：`await this.$dispatchCommand('OpenBookLoan', { bookId, bookName })`。
- **在自定义 React 页面中**：`await $dispatchCommand('OpenBookLoan', { bookId, bookName })`。

### 方式二：自定义 Vue 弹窗（`openComponentDialog`）

弹窗是纯前端交互、用 Vue 单文件写时，文件放插件 `wwwroot/dialogs/BookPreviewDialog.vue`（内部可用 `<AclDialog>` 或 `<fluent-dialog>`）。在命令脚本或自定义 Vue 页里，用 `aclDialogHost.js` 动态挂载：

```javascript
import { openComponentDialog } from '/_content/ACLPlugins.Core/vue-components/helpers/aclDialogHost.js';

export async function execute(context) {
  const row = context.currentRow || context.selectedRows?.[0];
  await openComponentDialog(
    '/_content/ACLPlugins.Library/dialogs/BookPreviewDialog.vue',
    { bookId: String(row.id ?? row.Id), bookName: row.name || row.Name },
    context
  );
}
```

`openComponentDialog` 会用 `vue3-sfc-loader` 加载 `.vue`，注入 `$toast` / `$command` / `vxe-table` 环境，关闭时销毁容器。

### 方式三：自定义 React 页面与弹窗（`ReactPage`）

在 `PageType.ReactPage`（`wwwroot/*.jsx`）里，宿主 `ReactContainer` 会向根组件注入与 Vue 对齐的交互 props。可以自己控状态画模态框，也可以直接调宿主公共弹窗：

```jsx
export default function LibraryBoardReact({
  $toast,
  $dialog,
  $command,
  $dispatchCommand,
  $importDialog
}) {
  async function handleLoan(book) {
    const ok = await $dialog.confirm('确认借阅', `确定借出《${book.name}》？`);
    if (!ok) return;

    // 1. 唤起后端 Blazor 弹窗命令
    await $dispatchCommand('OpenBookLoan', { bookId: String(book.id), bookName: book.name });

    // 2. 或直接执行后端 HTTP 命令并提示
    await $command('ArchiveBook', [String(book.id)]);
    $toast.success('操作已提交');
  }

  return (
    <div>
      <fluent-button appearance="primary" onClick={() => $importDialog('Book', { domainName: '图书' })}>
        导入图书
      </fluent-button>
    </div>
  );
}
```

## 4. 四端命令与弹窗 API 速查表

| 能力 | Blazor 页面（`.razor`） | 自定义 Vue 页（`.vue`） | 自定义 React 页（`.jsx`） | 实体页工具栏 JS 命令 |
|---|---|---|---|---|
| **消息提示（Toast）** | `IAppNotificationService.ShowSuccess(...)` | `this.$toast.success(...)` | `$toast.success(...)` | `window.HostUI.showSuccess(...)` |
| **确认框（Confirm）** | `IAppNotificationService.ConfirmAsync(...)` | `await this.$dialog.confirm(...)` | `await $dialog.confirm(...)` | `await window.HostUI.confirmAsync(...)` |
| **执行 HTTP 命令** | `ICommandDispatcher.DispatchAsync(...)` | `await this.$command(name, payload)` | `await $command(name, payload)` | `await window.HostUI.executeCommand(name, payload)` |
| **打开 Blazor 弹窗命令** | `IDialogService.ShowDialogAsync<T>(...)` | `await this.$dispatchCommand(name, payload)` | `await $dispatchCommand(name, payload)` | `await window.HostUI.dispatchCommand(name, payload)` |
| **打开 Vue 业务弹窗** | — | `await openComponentDialog(url, props, ctx)` | — | `await openComponentDialog(url, props, ctx)` |
| **打开目录查找弹窗** | — | `await openSelectionDialog(opts)` | — | `createLinkAppendCommand` / `openSelectionDialog` |
| **打开 Excel 导入弹窗** | — | `this.$importDialog(entity, opts)` | `$importDialog(entity, opts)` | 工具栏内置 `Import` 命令 |

## 5. 后端命令处理器基类

工具栏或自定义页调 `executeCommand` / `$command` 时，请求走 `POST /api/command/execute`，分发到插件 `Commands/` 下的处理器：

| 基类 | 适用场景 | 核心方法 |
|---|---|---|
| `ViewCommandHandler<TData, TResult>` | 通用业务命令（单条/批量、自定义参数） | `OnExecutingAsync` → `ExecuteCoreAsync(data, args)` → `OnExecutedAsync` |
| `EntityListCommandHandler<TEntity>` | 接收实体列表做批处理 | `OnSavingAsync` → `ProcessEntitiesAsync(entities, args)` → `OnSavedAsync` |
| `LinkAppendHandler<TRequest, TKey>` | 从目录弹窗多选记录追加到子表 | `LoadTargetsAsync`、`LoadExistingAsync`、`RejectAsync`（防越权必选）、`InsertAsync` |

处理器返回 `CommandResult.Success(msg, refresh: true)`、`CommandResult.Refresh(msg)`、`CommandResult.Fail(msg)` 或 `CommandResult.Open<TView>(id)`。前端自动做提示、表格刷新或视图跳转。
