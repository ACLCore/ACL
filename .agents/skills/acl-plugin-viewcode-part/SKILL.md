---
name: acl-plugin-viewcode-part
description: ACLPlugins 用 ContentView<T>、ViewCode、Silent、RouteKey、Part、CommandResult.Open 写「另一个按钮打开的详情」（审核壳、卡片、独立单据）。列表新增/修改写 PageView.OnDetails，见 acl-plugin-entity-module。
---

# ViewCode / ContentView / Part

列表新增、修改不在本 skill。那是 `PageView.OnDetails` + `SetEditMode`，见 `acl-plugin-entity-module`。

本 skill 只覆盖：**工具栏上另一个按钮，打开另一张详情**（审核壳、品质卡片、按类型分的单据）。那张页继承 `ContentView<T>`，用 `CommandResult.Open` 打开，不要改列表的 `SetEditMode`。

## 词表

| 词 | 是 | 不是 |
|---|---|---|
| **ViewCode** | 这一页的名字（路由/嵌入/保存校验）。`ContentView<T>` 按类名推导 | 表名 |
| **`ContentView<T>`** | 另一张内容页。字段写 `OnContent()` | 列表的新增/修改 |
| **`OnContent()`** | ContentView 的字段。框架把 `OnDetails` 封转到这里 | 列表 `OnDetails` |
| **部件 `Silent()`** | 静默页：不进菜单，进页权跟宿主（旧名 EmbeddedOnly / AsPart） | 新基类；不是 Layout Part 槽 |
| **Master** | 本页主表字段 | |
| **Child** | 本实体子表。过滤：`parentField eq 主表Id`。换套列：`BindChildProperty.UseView<T>()`，见 `acl-plugin-entity-module` | 另一张页；不是 Layout Part |
| **Part** | 另一张 `ContentView`。加载：`Id eq 主表某字段` | 子表；不是一段 Vue |
| **Panel** | 只有 Vue 才画得动的图 | 审核卡片 |
| **RouteKey** | 这页认领「某列表用哪个字段打开我」 | 框架猜字段 |

同实体可以有多张页。列表不写 `ViewCode` 则等于实体名。两个类抢同一显式 ViewCode → `Build` 抛错。

## 先选形态

| 场景 | 写法 |
|------|------|
| 工具栏另一个按钮打开一张详情 | `ContentView<T>` + `CommandResult.Open<TView>(id)` |
| 按类型进不同审核壳 | 各壳 `ContentView` + `RouteKey`；命令 `Open(scope, key, row)` |
| 给别的页嵌（审核卡片） | `ContentView<T>` + `View.Silent()`，重写 `OnContent()` |
| 壳：单据头 + 子表 + 卡片 | `ContentView<T>` + `Layout`：`Master` / `Child` / `Part` |

不要：把卡片做成 Panel；把另一张表写成 Child；用 ContentView 顶替列表新增/修改。

## 开发者怎么写

不合格单是 `QmsNcr`。列表页 `QmsNcrPageView` 的字段在 `OnDetails`。处置行是子表 `Dispositions`（外键 `NcrId`），静默页 `QmsNcrDispositionPageView` 不进菜单。关联检验单是子表 `InspLinks`。子表用 Child，不要写成 Part。

```csharp
public class QmsNcrPageView : PageView<QmsNcr>
{
    protected override void OnGlobal()
    {
        View.ViewCode("QmsNcr");
        View.DomainName("不合格单");
        View.BindChildProperty(p => p.Dispositions).Header("处置");
        View.BindChildProperty(p => p.InspLinks).Header("关联检验单");
        View.ConfigureToolbar(t =>
        {
            t.AddCreateCommand();
            t.AddEditCommand("查看/编辑");
            t.AddSaveCommand();
            t.AddCommand<CancelNcrHandler>("取消");
            t.AddCommand<SubmitNcrHandler>("提交审批");
            t.AddCommand<CloseNcrHandler>("确认关闭");
        });
    }

    protected override void OnDetails()
    {
        View.BindProperty(p => p.NcrNo).Header("单号");
        View.BindProperty(p => p.Status).Header("状态").Readonly();
        View.BindProperty(p => p.SourceType).Header("来源类型").Readonly();
        View.BindProperty(p => p.SourceId).Header("来源").Readonly();
        View.BindProperty(p => p.NgQty).Header("不合格数");
        View.BindProperty(p => p.Severity).Header("严重度");
        View.BindProperty(p => p.CancelReason).Header("取消原因").Readonly();
    }
}

public class QmsNcrDispositionPageView : PageView<QmsNcrDisposition>
{
    protected override void OnGlobal()
    {
        View.Silent();
        View.DomainName("处置行");
    }

    protected override void OnDetails()
    {
        View.BindProperty(p => p.DispositionId).Header("处置方式").Required();
        View.BindProperty(p => p.Qty).Header("数量").Required();
        View.BindProperty(p => p.Reason).Header("原因");
    }
}
```

校验写在实体上（属性特性 / `[BusinessRules]`），不写在页面里；多套 UI 共用同一套规则。

## 打开

已知 ViewCode 与不合格单 Id：

```csharp
return CommandResult.Open("QmsNcr", ncrId);
```

或 `CommandResult.Open<QmsNcrPageView>(ncrId)`。

- RouteKey 的 id 表达式取的是**来源行属性名**，本页 `T` 上可以没有该列：`RouteKey("QmsNcr", (int)QmsNcrSourceType.Inspection, "SourceId")`。当前不合格单页没有登记 RouteKey。
- `.Pass("NcrNo")` / `.Pass("PartnerName")` 进 URL query（`id` 之外的 context）
- 临时多带：`Open(scope, key, row, extras)`
- 未登记的 `(scope, key)` → 抛错

处置行是子表，外键 `NcrId`，用 Child。Part 只接主表上的一个 Id；不合格单上这个字段是 `CapaId`。`recordId` 仍是连接键，`.Pass` 仍进同一只 context 袋：

```csharp
View.BindChildProperty(p => p.Dispositions).Header("处置");
```

## 绑定

- Child：`parentId` = 宿主主键，`parentField` = 子表外键
- Part：`recordId` = 宿主行上的绑定字段（可以不是主键）
- 绑定值 `0` / `null`：不挂 Part，不查 `Id eq 0`

## 保存

`POST /api/data/{entity}/save?viewCode=`

- `{entity}` 是**该页的表**，不是宿主的表
- `viewCode` 是**该页**的 ViewCode
- 处置行是另一张表 → `/api/data/QmsNcrDisposition/save?viewCode=QmsNcrDisposition`
- 一次 save 只校验一页。跨表同事务：一个命令 + `IUnitOfWorkManager`
- 这页工具栏 `SaveData` 走这条；列表新增/修改仍走列表 PageView

## 渲染（框架做，业务页不写）

有 Layout → 只画 `PageLayoutHost`。无 Layout + 内容页 → 只画内联表单。否则 → 表。根上不要表单和 Host 并列。

`Refresh` 或 `$emit('saved')`：整页重拉。换 `?id=` 会重挂。

## 权限

- 顶层进页：查 `CMD.{模块}.{ViewCode}.View`。没权 → meta 403
- `Silent()`：不进菜单，不查自己的进页权；按钮仍查 `PermissionCode`（旧名 EmbeddedOnly / AsPart）
- 第一期没有 `AuthorizeWith`

## 不要

- 用 `EditWith` 把列表新增/修改接到 ContentView（新增/修改写本页 `OnDetails`）
- Helper / Face / variant / 第二套定位键
- `PagePart<T>` 基类、Zone / Shape / placement.json
- 空外键仍去查 `Id eq 0`
- 两次 HTTP save 当事务
