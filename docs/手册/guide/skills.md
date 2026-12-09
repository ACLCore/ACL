---
title: 开发规范
description: 任务对照表，以及 ContentView、命令弹窗、行内计算、主数据扩展与雪花主键。
outline: [2, 3]
---

# 开发规范

先看本章对照表，再跳到对应章节。下面几节补独立详情、命令弹窗、行内计算、主数据扩展和雪花主键。

## 1. 任务与手册章节对照

| 开发任务 | 对应章节 | 核心要求 |
|---|---|---|
| 新建插件工程与目录结构 | [插件](./plugin) | 备齐 6 个根目录入口文件；通过 `<Compile Include Link>` 显式链接实体，禁用 `*.cs` 通配符 |
| 声明实体、关联与保存校验 | [实体](./entity) | 继承 `BaseEntity` 并声明为 `partial class`；跨表取列用 `[Ref]`，本行公式用 `[Computed]`，保存校验集中在实体上 |
| 配置标准列表、查询与表单 | [PageView](./page) | 在 `PageView<T>` 中声明 `OnQuery`、`OnList`、`OnDetails`；不手写标准 CRUD 页面 |
| 工具栏命令与四端弹窗 | [命令与弹窗](./commands) | 标准弹窗用 `PageView` 元数据（`EntityFormModal`、`AclModalPicker`）；自定义弹窗支持 Blazor、Vue、React |
| 绑定弹窗、级联与下拉选择 | [选择器与数据源](./lookup) | 使用 `BindDataSource` 与 `.DisplayFrom`；不在表格传输层另建「值 → 文案」映射表 |
| 编写仓储写入与跨表事务 | [数据访问](./data) | 写入走 `IRepository<T>`、`IUnitOfWorkManager`、`DataOperations.SaveAsync`；禁用 `.In(list)` |
| 暴露自定义 HTTP 接口 | [API](./api) | 继承 `ApiEndpoint`，权限使用 `PermissionCodes.ForApi`（`API.` 前缀） |
| 登记侧栏菜单与页面权限 | [权限与菜单](./security) | 遵循 `SuperRoot / Root / Folder / Module` 四层模型；页面动作使用 `CMD.` 前缀 |
| 编码规则、页面配置与附件 | [平台内置能力](./platform) | `View.UsePageConfig` 注入配置齿轮与 `RegisterNumberRule` 自动发号；`View.UseAttachments()` 挂载附件页签 |
| 触发流程与发送多通道通知 | [工作流与通知](./workflows) | 注入 `IWorkflowManager` 触发/唤醒流程；注入 `INotificationService` 投递站内信、邮件与 IM |
| 编写提示与多语言词典 | [提示与多语言](./i18n-prompts) | 字段提示用 `.Info()`；四端反馈用 `IAppNotificationService` / `$toast`；`.po` 以中文原文为 `msgid` |
| 五库方言、懒加载封闭与组织基类 | [数据内核与架构约束](./conventions) | 五库方言收敛于 `ISqlDialect`；数据操作出线执行 `Seal`；按隔离语义选择 `BaseEntity` / `OrgEntity` / `SharedOrgEntity` |
| 接入业务助手工具 | [AI 能力](./ai) | 标注 `[AiTool("{area}.{action}")]`，权限使用 `AI.` 前缀；多工具协同在插件根目录编写 `SKILL.md` |
| 配置生产环境节点号 | [部署](./deploy) | 每个进程独立配置 `IdGenerator__WorkerId`（`0..1023`） |

## 2. 独立详情页与内嵌部件：`ContentView<T>`

主列表自带的新增与修改统一写在 `PageView<T>.OnDetails` 里。工具栏上的独立按钮要打开**另一张详情页**（审核壳、品质卡片、按单据类型分流的详情）时，用 `ContentView<T>`：

| 场景 | 实现方式 |
|---|---|
| 工具栏按钮打开独立详情页 | 定义继承 `ContentView<T>` 的视图（字段写在 `OnContent()`），命令返回 `CommandResult.Open<TView>(id)` |
| 按行字段分流至不同审核壳 | 各审核壳继承 `ContentView<T>` 并声明 `RouteKey`，命令调用 `CommandResult.Open(scope, key, row)` |
| 作为内嵌卡片挂入其他页面 | 在视图 `OnGlobal()` 中调用 `View.Silent()`（不进菜单，访问权限跟随宿主页面） |
| 组合单据头、子表与内嵌卡片 | 在 `Layout` 中组合 `Master`（主表字段）、`Child`（1:N 子表）与 `Part`（另一张 `ContentView`） |

同一个实体可以有多张视图，用 `ViewCode` 区分（未显式声明时默认取类名推导值；两个视图类不得声明相同的显式 `ViewCode`）。实体自身的 1:N 从属集合始终用 `Child`（需要替换列集合时用 `BindChildProperty.UseView<TView>()`），不要把从属子表配成 `Part`。

## 3. 命令与弹窗选型

| 交互场景 | 标准实现方式 |
|---|---|
| 实体标准新增与修改弹窗 | `View.SetEditMode(EditMode.Dialog)`，由框架内置 `EntityFormModal` 自动渲染 `OnDetails` 并提交 `EntityCrud` |
| 子表从主数据目录批量选行追加 | 工具栏声明 `AddCommand<THandler>().RequireParent().BindDataSource<TSource>()`，前端命令脚本使用 `createLinkAppendCommand` 或 `openSelectionDialog` |
| 按钮跳转独立详情或审核壳 | 后端命令返回 `CommandResult.Open` |
| 简单确认或消息提示 | 调用当前前端栈的 `Toast` / `Confirm` 服务 |
| 复杂自定义弹窗（权限树、向导） | 编写使用 `<FluentDialogBody>` + `[CascadingParameter] IDialogInstance` 的 FluentUI v5 Blazor 组件，通过 `IDialogService.ShowDialogAsync` 或前端 `HostUI.dispatchCommand` 打开 |

工具栏自定义命令的前端脚本放在 `wwwroot/commands/{Action}Command.js`。调后端 `ICommandHandler` 用 `executeCommand`；从 Vue/JS 命令里唤起 Blazor 弹窗用 `HostUI.dispatchCommand`（走宿主界面桥，不发往 `/api/command/execute`）。

## 4. 行内计算与条件样式

行内编辑要实时联动或按条件着色时，按下面分级做。不要为单元格联动单独开 HTTP 计算接口：

| 需求 | 配置位置与写法 |
|---|---|
| 简单算术写回本行字段 | `OnGlobal` 中声明 `View.BindComputed(p => p.Target, p => 表达式)`，并在 `OnList` 中把结果列设为 `.Readonly()` |
| 多字段分支或跨行联动 | `OnGlobal` 中声明 `View.WithClientScript("/_content/.../RowCalc.js")`，脚本导出 `onCellChange` |
| 整行条件样式 | `OnGlobal` 中声明 `View.AddRowStyleRule(predicate, inlineStyle)` |
| 单元格条件样式 | `OnList` / `OnDetails` 中链式调用 `.StyleWhen(predicate, inlineStyle)` |
| 持久化权威计算结果 | 在实体 `[BusinessRules]` 的 `OnSavingAsync` 中调用同一领域规则重算，前端脚本仅负责更新未保存草稿 |

所有内联样式与组件样式的颜色、字号、间距都要引用 `--acl-*` CSS 变量（如 `var(--acl-color-danger-text)`），不要在代码里硬编码色值。

## 5. 主数据字段扩展边界

物料、图书等跨模块共用的基础主数据，扩展字段时按三类归属划分，保持主数据表结构收敛：

1. **主数据本表列**：多个业务模块共同作为筛选或关联条件的核心属性，直接定义在主数据实体上。
2. **业务模块自有扩展表**：特定业务模块（如质检、仓储）需要参与自身计算或筛选的字段，由该业务插件定义独立表（1:1 扩展表与主数据同主键并标注 `[HardDelete]`），通过实现 `IEntityPagePartContributor` 把静默视图挂到主数据详情页的 `ContributedParts()` 页签槽位。打开页签时不预先插入空行，只在用户点保存时写入。
3. **实施期自定义属性**：仅供展示或人工录入的描述性字段，通过平台自定义属性功能配置，不占用业务计算字段名。

主数据实体采用软删除；删除主数据时不级联清空业务模块扩展表或历史引用。

## 6. 雪花主键全链路字符串约定

系统主键是 64 位雪花整型（18～19 位十进制数），超出 JavaScript `Number.MAX_SAFE_INTEGER`（$2^{53}-1$）。

- **后端序列化**：数据操作、控制器与命令管道已统一把 `long` 序列化为 JSON 字符串，并支持从字符串反序列化回 `long`。
- **前端透传**：在 Vue、React 与命令 JS 脚本中，主键必须始终保持 `String` 类型原样传递，严禁调用 `Number(id)`、`parseInt(id, 10)` 或一元 `+id` 转换。
