---
title: 工作流与通知
description: IWorkflowManager 触发/扩展节点，INotificationService 多通道投递。
outline: [2, 3]
---

# 工作流与通知

工作流在 `ACLPlugins.Workflows`，通知在 `ACLPlugins.Notifications`。业务插件不要直接引用实现工程，只引用 `ACLPlugins.Workflows.Abstractions` 与 `ACLPlugins.Notifications.Abstractions`。

## 1. 工作流引擎（Workflows）

工作流模块提供可视化流程设计器（`/workflow/designer`）、流程定义管理（`/entity/WorkflowDefinition`）、运行实例日志（`/entity/WorkflowInstance`）与流程变量管理（`/entity/WorkflowVariable`）。

### 内置活动节点（Activity）

| 类别 | 内置节点 | 功能说明 |
|---|---|---|
| **触发器** | `StartActivity`、`HttpTriggerActivity`、`TimerTriggerActivity`、`WorkOrderReleasedActivity` | 手动启动、HTTP Webhook 触发、Cron/定时触发、业务单据事件触发 |
| **流程控制** | `ConditionBranchActivity`、`ForkActivity`、`JoinActivity`、`CallSubflowActivity`、`EndActivity` | Jint JavaScript 条件分支、并行分支、汇聚等待、调用子流程、结束节点 |
| **人工与业务** | `UserApprovalActivity`、`OperationActivity`、`SendNotificationActivity` | 人工审批（挂起等待外部唤醒）、工序流转（支持 `Completed` / `Rework` / `Scrapped` 出口）、发送通知 |
| **数据处理** | `SetVariableActivity`、`ConsoleLogActivity` | 读写流程变量、输出带变量插值的步骤日志 |

### 在业务插件中触发或唤醒流程

注入 `IWorkflowManager`。在单据保存或命令执行后，按事件名触发已上线的流程；或按 `correlationId` 唤醒挂起中的实例：

```csharp
public class BorrowApprovalService
{
    private readonly IWorkflowManager _workflows;

    public BorrowApprovalService(IWorkflowManager workflows)
    {
        _workflows = workflows;
    }

    public Task TriggerBorrowSubmittedAsync(BookBorrow borrow)
    {
        var input = new Dictionary<string, object?>
        {
            ["borrowNo"] = borrow.BorrowNo,
            ["bookCode"] = borrow.BookCode
        };
        return _workflows.TriggerEventAsync(
            activityName: "BorrowSubmitted",
            input: input,
            correlationId: borrow.Id.ToString());
    }
}
```

### 扩展自定义工作流节点（`TaskActivity` / `EventActivity`）

要贡献自定义节点时，继承 `TaskActivity`（同步执行后沿 `"Done"` 推进）或 `EventActivity`（事件触发器及执行后挂起等待外部唤醒的节点；`BlockingActivity` 是引擎记录挂起状态的密封 DTO，不是活动基类）。宿主加载插件时会扫描并注册到 `IActivityRegistry`。设计器画板与工作流 AI Copilot 会直接识别：

```csharp
using ACLPlugins.Workflows.Abstractions;

namespace ACLPlugins.Library.Activities;

[Activity(
    name: "CheckBookOverdue",
    displayName: "检查图书超期状态",
    category: ActivityCategories.Action,
    outcomes: ["Normal", "Overdue"],
    Description = "检查读者是否存在超期未还图书并按结果分流")]
[ActivityProperty("readerVariable", DisplayName = "读者工号变量名", Required = true, DefaultValue = "readerCode")]
public sealed class CheckBookOverdueActivity : TaskActivity
{
    public override string Name => "CheckBookOverdue";
    public override string DisplayName => "检查图书超期状态";

    public override IEnumerable<string> GetPossibleOutcomes() => ["Normal", "Overdue"];

    public override Task<ActivityExecutionResult> ExecuteAsync(
        WorkflowExecutionContext context,
        ActivityContext activityContext)
    {
        var readerVar = activityContext.GetProperty<string>("readerVariable") ?? "readerCode";
        var hasOverdue = false; // 按 readerVar 调用仓储或领域服务判定
        return Task.FromResult(ActivityExecutionResult.Outcome(hasOverdue ? "Overdue" : "Normal"));
    }
}
```

### 多台宿主

多台宿主连同一个库，每台都跑定时扫描。谁执行由数据库里的条件更新决定，不单留一台当工作流服务器，也不另加 Redis 锁或 Quartz。取舍见设计决定 `0008`。

部署时：

- 每台进程使用不同的 `WorkerId`（见 [部署](./deploy)）。
- 会执行流程的节点加载同一套插件。
- 人工启动和 Webhook 由接到请求的那台执行。
- 要在多台之间传递的业务事件走共享队列（RabbitMQ 或 Redis Streams），一条消息只交给一台。跨插件共享事件建议放在 `ACLPlugins.Abstractions`（宿主共享契约与活动插件程序集内的事件类型均可被消费端识别）。

写节点和触发代码时：

- 唤醒或继续一条挂起实例，走引擎的领取（`Halted → Executing`）。不要先读出状态再自己改成执行中。
- 同一业务单据重复触发时带上稳定的 `correlationId`，让同一次触发只能留下一条未结束实例。
- 节点里发出的邮件、HTTP、外部写入用业务幂等键。进程在写回之前退出，这段活动会再跑一遍。

定时槽位要分成待启动、已启动、已跳过；执行中的实例记下 `WorkerId`，对应租约过期后才允许别的进程收回；写回要带领取时的版本；唤醒要扫完匹配的挂起行。这四条是目标做法，当前引擎还没有全部做到。

## 2. 多通道通知系统（Notifications）

通知系统提供统一发送门面、HTML 净化、模板渲染、收件人解析和异步发件箱（Outbox）投递。另有站内信收件箱（`/inbox`）与通知通道配置页（`/notification-channels`）。

### 支持的通知通道

| 通道标识 | 通道说明 |
|---|---|
| **站内信（InApp）** | 写入用户站内收件箱，支持富文本 HTML 净化（`INotificationHtmlSanitizer`）、附件下载与未读计数实时提示 |
| **电子邮件（Email）** | 基于 MailKit 的 SMTP 邮件发送，支持 MIME 附件与 HTML 正文 |
| **阿里云短信（AliyunSms）** | 短信模板参数签名发送 |
| **企业微信 / 钉钉 / 飞书** | `WeCom`、`DingTalk`、`Feishu` 机器人或应用消息推送，内置 Webhook 签名与 Token 缓存 |

各通道启停、密钥与发件参数在「**系统 → 系统设置 → 通知通道**」维护。修改后经 `NotificationOptionsReloadSignal` 即时生效。

### 在业务插件中发送通知

注入 `INotificationService`（不要和前端弹窗服务 `IAppNotificationService` 搞混）。用 `RecipientSelector` 按用户、角色或组织指定收件人：

```csharp
public class OverdueReminderService
{
    private readonly INotificationService _notifications;

    public OverdueReminderService(INotificationService notifications)
    {
        _notifications = notifications;
    }

    public Task SendReminderAsync(long userId, string bookName)
    {
        var request = new NotificationRequest
        {
            SubjectOverride = "图书归还提醒",
            BodyOverride = $"您借阅的《{bookName}》即将到期，请及时归还。",
            ChannelIds = [NotificationChannelIds.InApp],
            Recipients = new RecipientSelector { UserIds = [userId] }
        };
        return _notifications.SendAsync(request);
    }
}
```

请求先做幂等校验并写入发件箱，再由后台 `NotificationOutboxDispatcher` 投递到各通道。这样外部网络调用不会堵住业务主事务。
