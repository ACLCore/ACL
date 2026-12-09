---
title: 提示与多语言
description: 字段气泡、四端 Toast/Confirm、AppException 与 .po 词典。
outline: [2, 3]
---

# 提示与多语言

提示分三层：字段辅助、界面反馈、服务端业务异常。多语言统一走 GNU gettext `.po`：简体中文原文就是 `msgid`。业务代码不用造英文资源键。前后端共用同一份词典。

在 `PageView` 列标题、字段提示、枚举标签、菜单名称、命令提示以及后端异常消息里，一律直接写简体中文原文。默认 `zh-CN` 请求在运行期短路返回原文（零查表）。切到 `en-US` 等语言时，前后端用预合并的 `.po` 词典匹配翻译。

## 1. 三类提示场景怎么选

| 提示类别 | 触发时机与表现形态 | 声明或调用入口 |
|---|---|---|
| **字段级辅助提示（Info / Tooltip / Placeholder）** | 表单标签或查询条件旁显示 `ⓘ` 图标，悬停/点击弹出气泡卡片；输入框内显示灰字占位说明 | `PageView` 属性链式调用 `.Info(...)` / `.Tooltip(...)`、实体 `[Display(Description = "...")]`、修改确认 `.ConfirmOnChange(...)` |
| **界面操作反馈（Toast / MessageBar / Confirm / MessageBox）** | 右上角轻提示、顶部消息条、删除/危险操作二次确认框、模态消息框 | Blazor `IAppNotificationService`、Vue `this.$toast` / `this.$dialog`、React `$toast` / `$dialog`、命令脚本 `window.HostUI` |
| **服务端业务阻断提示（`AppException`）** | 保存、命令或 API 校验不通过时中断执行，前端自动提取清洁文案并展示错误提示（附 `traceId`） | 后端抛出 `InvalidRequestException`、`DuplicateException`、`NotFoundException`、`ConflictException`、`ForbiddenException` |

## 2. 字段级提示（`PageView` 与实体声明）

### 2.1 字段气泡提示（`.Info` / `.Tooltip`）

在 `PageView<T>` 的 `OnQuery()`、`OnList()` 或 `OnDetails()` 里，对属性链式调用 `.Info(text, placement)`（别名 `.Tooltip(...)`）。前端会在标签右侧渲染 `ⓘ`。悬停或键盘聚焦时弹出说明卡片：

```csharp
protected override void OnDetails()
{
    View.BindProperty(p => p.Code)
        .Header("索书号")
        .Required()
        .Info("按中图法分类号加种次号编制，保存后不可修改。", InfoPlacement.Top);

    View.BindProperty(p => p.Status)
        .Header("馆藏状态")
        .ConfirmOnChange("修改馆藏状态将同步影响借阅可用性，是否继续？");
}
```

- **弹出方向（`InfoPlacement`）**：支持 `Top`（默认）、`Bottom`、`Left`、`Right`。
- **值变更二次确认（`.ConfirmOnChange`）**：用户改关键字段时，前端先弹确认框；取消则恢复原值。
- **输入框占位提示（Placeholder）**：实体属性标 `[Display(Name = "索书号", Description = "例如：TP311/42")]`，表单生成器会把 `Description` 映射为 `placeholder`。

`MetaTextLocalizer` 输出视图元数据时，会用当前插件的程序集词典翻译这些文本：`DomainName`、字段 `Header/Label`、分组名 `Group`、气泡提示 `Info/Tooltip`、变更确认 `ConfirmOnChange`、工具栏命令 `Label/Description`、枚举选项标签以及筛选树标题。

## 3. 界面操作反馈（Toast / Confirm / MessageBox）

宿主层封装了统一的 Fluent UI 反馈服务。Blazor、自定义 Vue、自定义 React 与工具栏 JS 命令四端 API 语义对齐。

::: danger 区分两个通知接口
- **`IAppNotificationService`**（位于 `ACLPlugins.UI.Definition.Services`）：当前浏览器会话的界面交互提示（Toast、Confirm、MessageBox、MessageBar）。
- **`INotificationService`**（位于 `ACLPlugins.Notifications.Abstractions`）：跨用户的业务消息投递（站内信收件箱、邮件、短信、企微/钉钉/飞书），见[工作流与通知](./workflows)。
:::

### 3.1 四端调用速查表

| 交互类型 | Blazor 组件（`@inject IAppNotificationService Notify`） | 自定义 Vue 页（`this.*`） | 自定义 React 页（Props） | 工具栏 JS 命令（`window.HostUI`） |
|---|---|---|---|---|
| **成功轻提示** | `Notify.ShowSuccess("保存成功")` | `this.$toast.success(this.t('保存成功'))` | `$toast.success('保存成功')` | `HostUI.showSuccess(AclI18n.t('保存成功'))` |
| **错误轻提示** | `Notify.ShowError("操作失败", ex)` | `this.$toast.error(this.t('操作失败'))` | `$toast.error('操作失败')` | `HostUI.showError(AclI18n.t('操作失败'))` |
| **警告 / 信息轻提示** | `Notify.ShowWarning(msg)` / `ShowInfo(msg)` | `this.$toast.warning(msg)` / `info(msg)` | `$toast.warning(msg)` / `info(msg)` | `HostUI.showWarning(msg)` / `showInfo(msg)` |
| **顶部消息条** | `Notify.ShowMessageBar(msg, "warning")` | `this.$message.warning(msg)` | `$message.warning(msg)` | `HostUI.showMessageBar(msg, 'warning')` |
| **二次确认框** | `await Notify.ConfirmAsync("删除确认", "确定删除？")` | `await this.$dialog.confirm(this.t('删除确认'), ...)` | `await $dialog.confirm('删除确认', ...)` | `await HostUI.confirmAsync('删除确认', ...)` |
| **模态消息框** | `await Notify.ShowMessageBoxAsync(msg, title, "error")` | `await this.$messageBox.error(title, msg)` | `await $messageBox.error(title, msg)` | `await HostUI.showMessageBoxAsync(msg, title, 'error')` |

- **危险操作自动警示**：`ConfirmAsync` 检测到标题或正文含「删除」「清空」「移除」「注销」时，会切成警告色图标与「删除确认」标题。
- **后端命令直接返回提示**：在 `ICommandHandler` 里不必注入 `IAppNotificationService`。直接返回 `CommandResult.Success("归档成功", refresh: true)` 或 `CommandResult.Fail("状态不允许归档")`。前端运行器会弹出对应 Toast。

## 4. 服务端业务异常提示（`AppException`）

保存规则（`[BusinessRules]`）、命令处理器（`ICommandHandler`）或自定义接口（`ApiEndpoint`）要阻断操作并告诉用户原因时，抛 `AppException` 的内置密封子类：

```csharp
// ✅ 正确：使用占位符模板重载，既能原样提示用户，又能命中 .po 多语言词典
if (book.IsLoaned)
{
    throw new InvalidRequestException("图书 {0} 当前处于借出状态，不能归档。", book.Code);
}

// ✅ 正确：唯一键冲突标准提示（生成 "{0} {1} 已存在。"）
throw DuplicateException.AlreadyExists("索书号", book.Code);
```

```csharp
// ❌ 错误 1：使用 C# 字符串插值 $"..."，会导致多语言词典无法匹配模板
throw new InvalidRequestException($"图书 {book.Code} 当前处于借出状态，不能归档。");

// ❌ 错误 2：抛出 InvalidOperationException 或 Exception，会被异常映射器判定为内部故障并屏蔽原文
throw new InvalidOperationException("图书已借出");
```

| 异常子类 | 错误码（`KnownErrorCodes`） | HTTP / 网关语义 |
|---|---|---|
| `InvalidRequestException` | `INVALID_REQUEST` | 参数校验失败、必填缺失、业务状态前置条件不满足 |
| `DuplicateException` | `DUPLICATE` | 编码或业务唯一键与数据库既有记录冲突 |
| `NotFoundException` | `NOT_FOUND` | 目标记录不存在 |
| `ConflictException` | `CONFLICT` | 乐观并发版本冲突或单据正在被其他操作占用 |
| `ForbiddenException` | `FORBIDDEN` | 功能无权限（`ForbiddenException.NoPermission`，客户端仅见「无权限」）或越过组织范围（`ForbiddenException.OutOfScope`） |
| `UnauthenticatedException` | `UNAUTHENTICATED` | 未登录或会话已过期 |

## 5. 多语言（PO 国际化）完整处理流程

ACLPlugins 用 GNU gettext `.po` 管理译文（详见架构决定 `0005`）。

```mermaid
flowchart TB
  Code["业务代码与 PageView<br/>直接编写中文原文（msgid）"] --> PO["插件 Localization/en-US.po<br/>维护 msgid → msgstr 译文"]
  PO --> Build["MSBuild 构建自动复制至<br/>plugins/{Plugin}/Localization/"]
  Build --> Registry["Shell 启动：PoCatalogRegistry<br/>预合并为 FrozenDictionary（带 ETag）"]
  Registry --> Backend["后端翻译：UiText.T / MetaTextLocalizer<br/>翻译视图元数据、枚举与 AppException"]
  Registry --> Frontend["前端拉取：GET /api/i18n/catalog?plugin=<br/>Vue this.t() / JS AclI18n.t()"]
```

### 5.1 在插件中创建 `.po` 词典文件

在插件工程根目录创建 `Localization/en-US.po`（不必改 `.csproj`；构建目标会复制到 `plugins/{Name}/Localization/en-US.po`）：

```po
msgid ""
msgstr ""
"Language: en-US\n"
"Content-Type: text/plain; charset=UTF-8\n"
"Plural-Forms: nplurals=2; plural=(n != 1);\n"

msgid "图书"
msgstr "Books"

msgid "索书号"
msgstr "Call Number"

msgid "书名"
msgstr "Book Title"

msgid "选择图书"
msgstr "Select Book"

msgid "图书 {0} 当前处于借出状态，不能归档。"
msgstr "Book {0} is currently on loan and cannot be archived."
```

### 5.2 词典合并优先级与缓存

Shell 构建或插件重载时，`PoCatalogRegistry` 扫描宿主与所有启用插件的 `Localization/{culture}.po`，按以下优先级预合并为不可变的 `FrozenDictionary<string, string>`：

`CurrentPlugin -> GlobalCatalog (Host + ActivePlugins) -> zh-CN Fallback`

- **零开销中文短路**：请求语言为默认 `zh-CN` 时，`UiText.T`、`MetaTextLocalizer` 与前端 `AclI18n.t` 直接返回中文原文，不做字典查找，也不需要 `zh-CN.po`。
- **ETag 协商缓存**：前端挂载插件视图时请求 `GET /api/i18n/catalog?plugin=Library`，响应带内容哈希生成的 `ETag`；词典未变则返回 `304 Not Modified`。

### 5.3 后端与前端代码中的调用写法

1. **后端 C# 代码（`UiText.T`）**：
   - `PageView` 元数据、实体 `[Required]` / `[MaxLength]` 默认提示与 `AppException(template, args)` 已由框架自动调用 `UiText.T`，业务代码不必手动包裹。
   - 自定义服务或导出表头要手动翻译时，调用 `UiText.T(GetType().Assembly, "共导出 {0} 本图书", count)`。
2. **Blazor 组件（`.razor`）**：
   - 模板里直接写 `@ACLPlugins.Abstractions.Localization.UiText.T("切换组织")`。
3. **Vue 组件（`.vue`）**：
   - 宿主挂载 Vue 应用时已通过 `AclHostUi.injectVueApp` 全局注入 `t` 与 `$t`。
   - 模板用 `t('请输入{0}...', fieldLabel)`，脚本用 `this.t('保存成功')`：

```vue
<template>
  <span>{{ t('请输入{0}...', fieldLabel) }}</span>
</template>
```
4. **工具栏命令或原生 JS 脚本（`.js`）**：
   - 调用 `window.AclI18n.t('请先选择要归档的图书。')`。

### 5.4 语言切换与双向识别

- **切换入口**：语言由 ASP.NET Core `UseRequestLocalization` 统一解析。优先级：浏览器 Cookie `.AspNetCore.Culture` →「系统 → 系统设置 → 基础设置」中的 `DefaultLanguage` → 默认 `zh-CN`。
- **文化与格式隔离**：切界面语言只改 `CurrentUICulture`。`CurrentCulture` 始终固定为 `zh-CN`，金额、数值与日期格式不会因切英文界面而变解析行为。
- **Excel 导入双向兼容**：解析表头、枚举单元格及布尔值（`是/否`、`True/False`）时，同时识别中文原文与所有已注册语言的译文。
