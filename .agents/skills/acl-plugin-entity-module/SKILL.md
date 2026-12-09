---
name: acl-plugin-entity-module
description: ACLPlugins 框架中使用 PageView&lt;T&gt; / PageViewConfig&lt;T&gt; 开发实体列表页的规范指南。一个文件同时定义 UI 配置与业务规则钩子。同实体多页、ContentView、Silent、RouteKey、Layout.Part 见 acl-plugin-viewcode-part。子表换套 UI 用 BindChildProperty.UseView。
---

# ACLPlugins PageView 开发规范指南

## 概述

`PageView<T>` 是 ACLPlugins 框架中的**统一页面基类**，它将 `PageViewConfig<T>`（UI 配置）与业务规则/生命周期钩子合并为一个类。开发者只需继承此类，即可在一个文件中同时定义页面展现与业务逻辑。

仅需 UI、无需钩子时，可直接继承 `PageViewConfig<T>`。

**开发口诀：** "底层建实体 → 插件写 PageView → 遇非标加 Controller"

默认仍是**一张列表页**（ViewCode 等于实体名）。**新增/修改的字段写本页 `OnDetails`。** 默认行内（`EditMode.Inline`，改的是 `OnList` 列）。弹窗 `View.SetEditMode(EditMode.Dialog)`，本页页签 `View.SetEditMode(EditMode.Tab)`，打开的都是本页 `OnDetails`。另一个按钮打开审核壳/卡片 → 见 `acl-plugin-viewcode-part`。

## 核心原则 (CRITICAL)

1. **实体必须共享**：实体类（如 `Supplier.cs`）放在 `ACL.SharedEntities` 共享库中，保持纯净，不放任何 UI 或业务逻辑标签。
2. **PageView 放在插件 Pages 目录**：如 `Pages/SupplierPageView.cs`。
3. **带钩子用 `PageView<T>`，纯 UI 用 `PageViewConfig<T>`**。
4. **钩子方法全部可选**：`PageView<T>` 上仅查询与填充生命周期钩子（`OnFillingAsync`、`OnQuerying`、`OnFilterParsingAsync`、`OnFetchedAsync`、`FetchDataAsync`）为 `virtual`，不需要时不用重写（无 `OnSaving` 钩子）。
5. **标准生命周期配置方法**：使用 `OnGlobal`、`OnList`、`OnDetails`、`OnQuery` 配置元数据。
6. **标签用 `.Header(...)`**（或 `.Label(...)`），没有 `.HasLabel(...)`。

## 标准 PageView 模板（最小可用版本）

```csharp
using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.OrderManager
{
    public class OrderPageView : PageView<Order>
    {
        protected override void OnGlobal()
        {
            View.DomainName("订单管理");
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.OrderNo).Header("订单编号");
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.OrderNo).Header("订单编号");
            View.BindProperty(p => p.CustomerName).Header("客户");
            View.BindProperty(p => p.Status).Header("状态");
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.OrderNo).Header("订单编号").Required();
            View.BindProperty(p => p.CustomerName).Header("客户").Required();
        }
    }
}
```

## 完整 PageView 模板（含钩子）

```csharp
using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using SqlSugar;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ACLPlugins.SupplierManager
{
    public class SupplierPageView : PageView<Supplier>
    {
        protected override void OnGlobal()
        {
            View.DomainName("供应商管理");
            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddCommand<SyncErpHandler>();
                toolbar.AddSaveCommand();
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.Code).Header("供应商编码")
                .SearchLike()
                .EnableSearchOnEnter();
            View.BindProperty(p => p.Name).Header("供应商名称")
                .SearchLike();
            View.BindProperty(p => p.Status).Header("状态")
                .AsDropdown();
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.Code).Header("供应商编码");
            View.BindProperty(p => p.NameHtml).Header("供应商名称");
            View.BindProperty(p => p.Status).Header("状态");
            View.BindProperty(p => p.Type).Header("供应商类型").AsDropdown();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.Code).Header("供应商编码").Required();
            View.BindProperty(p => p.Name).Header("供应商名称").Required();
            View.BindProperty(p => p.Status).Header("状态");
            View.BindProperty(p => p.Type).Header("供应商类型").AsDropdown();

            View.BindChildProperty(p => p.AddressList).Header("地址簿");
            View.BindChildProperty(p => p.MaterialList).Header("物料资质");
            // 同实体多套子表 UI：.UseViewCode("Xxx") / .UseView<TPageView>()，数据仍走子实体名
        }

        // 弹窗选择列现由 DataSource<T> / TreeDataSource<T> 的 BuildColumns(...) 声明，见 acl-plugin-lookup-ui。

        // 保存校验不写在这里。字段规则用实体属性上的特性，业务规则用实体类上的 [BusinessRules]，
        // 见 acl-plugin-entity-definition「保存校验写在实体上，不写在 PageView」小节。

        protected override IQueryable<Supplier> OnQuerying(
            IQueryable<Supplier> query, string filter, IServiceProvider sp)
        {
            return query;
        }
    }
}
```

## 可重写的方法速查表

### UI 配置方法（继承自 PageViewConfig）

| 方法 | 用途 | 必须重写？ |
|------|------|-----------|
| `OnGlobal()` | 设置领域名称、工具栏按钮 | 推荐 |
| `OnQuery()` | 配置查询栏字段 | 推荐 |
| `OnList()` | 配置列表列 | 推荐 |
| `OnDetails()` | 本页新增/修改表单（弹窗和本页 Tab 用） | 弹窗/页签时推荐；行内编辑用 `OnList` |
| `OnImport()` | 配置 Excel 导入列（不写则回退表单可写标量） | 可选 |

### 属性配置 Fluent API

| 方法 | 用途 |
|------|------|
| `.Header("标签")` / `.Label("标签")` | 设置显示名称 |
| `.Required()` | 标记为必填 |
| **格式化与精度 (.Format)** | |
| `.Format("N2")` / `.Format("N4")` / `.Format("N5")` | 数值/小数千分位（`1,234.50`、`0.1234`、`1,234.56789`） |
| `.Format("0.00")` / `.Format("0.0000")` | 数值/小数无千分位（`1234.50`、`0.1234`） |
| `.Format("C2")` | 人民币货币金额（`¥1,234.50`） |
| `.Format("P2")` | 百分比（`85.50%`） |
| `.Format("yyyy-MM-dd HH:mm:ss")` | 年月日 时分秒（`2026-08-28 14:30:00`） |
| `.Format("yyyy-MM-dd")` | 纯年月日（`2026-08-28`） |
| `.Format("HH:mm:ss")` | 纯时分秒（`14:30:00`） |
| **控件呈现 (.As...)** | |
| `.AsCheckbox()` | 勾选框（布尔） |
| `.AsSwitch()` | 开关控件 |
| `.AsDate()` | 日期选择器（yyyy-MM-dd） |
| `.AsDateRange()` / `.SearchDateRange()` | 日期范围区间双框（yyyy-MM-dd 至 yyyy-MM-dd） |
| `.AsDateTime()` | 日期时间选择器（含时分秒） |
| `.AsDateTimeRange()` / `.SearchDateTimeRange()` | 日期时间范围区间双框（含时分秒起止） |
| `.AsTime()` | 时间选择器 |
| `.AsPassword()` | 密码输入框 |
| `.AsMemo()` | 多行文本域（Textarea） |
| `.AsDropdown()` | 单选下拉框（自动适配 C# Enum / 字典） |
| `.AsMultiDropdown()` | 多选标签下拉框（Fluent Badge + MultiSelect） |
| `.AsImage()` | 图片上传/展示组件 |
| `.AsLookup(...)` | 实体弹窗选择器 |
| `.AsCascader(...)` | 树形多级级联选择器 |
| **网格排版 (WPF Grid 风格)** | |
| `View.ColumnDefinitions("260px", "260px", "260px")` | 定义网格列宽 |
| `.GridRow(1)` | 指定行位置（1-indexed） |
| `.GridColumn(1)` | 指定列位置（1-indexed） |
| `.ColSpan(2)` | 跨列宽度（占用多列） |
| **表格控制** | |
| `View.HideSeq()` / `View.ShowSeq()` | 隐藏/显示表格首列序号列 |
| `View.HideCheckbox()` / `View.ShowCheckbox()` | 隐藏/显示表格复选框列（默认不显示；批量多选时再 `ShowCheckbox()`） |
| `View.AllowRowDrag()` | 列表允许拖拽行排序（拖完写 `sortOrder`）。**勿与 `UseTreeGrid` 同开**（框架会忽略拖拽） |
| `View.InsertNewRowAt(NewRowPosition.Last)` | 点「新增」时空白行插在最后一行。不写时主表和子表都插在第一行。子表写在子页面上。列表已加载全部行时，追加会把 `SortOrder` 写成当前最大序号加一 |
| `View.UseTreeGrid(x => x.ParentId)` | 主表树形表格（扁平 `parentId`，默认 `Transform=true`）。与左侧 `UseFilterTree` 数据源不同；FilterTree 过滤若只返回子节点、缺父节点，transform 会把孤儿提成根 |
| `.AsTreeNode()` | 仅在 `HideSeq()` 时使用：标记业务列为树展开列；默认有序号列时展开三角挂在最左侧序号列 |
| **查询匹配 (.Search...)** | |

树形列表示例（库表扁平 `ParentId`；展开图标默认在最前序号列）：

```csharp
protected override void OnList()
{
    View.UseTreeGrid(x => x.ParentId); // Transform=true，RootParentValue 默认 "0"；保存前 null 会还原为 0
    View.BindProperty(p => p.Code).Header("编码");
    View.BindProperty(p => p.Name).Header("名称");
    // 若 HideSeq()，再对某业务列 .AsTreeNode()
    // 不要同时 AllowRowDrag()
}
```
| `.SearchLike()` | 启用模糊查询（Contains / %keyword%） |
| `.SearchIn()` | 集合包含查询（IN 操作符） |
| `.SearchStartsWith()` | 前缀匹配（Like 'xxx%'） |
| `.SearchEndsWith()` | 后缀匹配（Like '%xxx'） |
| `.SearchGreaterThan()` | 大于比较（>） |
| `.SearchGreaterThanOrEqual()` | 大于等于比较（>=） |
| `.SearchLessThan()` | 小于比较（<） |
| `.SearchLessThanOrEqual()` | 小于等于比较（<=） |
| `.SearchNotEqual()` | 不等于比较（!=） |
| `.EnableSearchOnEnter()` | 回车/改变值即时触发搜索 |
| **数据源绑定 (.BindDataSource)** | |
| `.BindDataSource<TSource>()` / `.BindDataSource("Key")` | 绑定 `FieldDataSource` 数据源，后接 `.AsLookup()` / `.AsCascader()` / `.AsDropdown()` |
| `.DisplayFrom(p => p.DisplayProp)` | 指定列表展示与 Excel 导出读取的展示属性（如外键/集合列对应的名称属性） |
| `.Parameter("name", p => p.Field)` | 向数据源传递行字段或常量参数 |
| `.Fill<TRow>(f => f.Set(p => p.Target, r => r.Source))` | 选中后将选型行字段抄写到当前行可写字段 |
| **动态条件钩子** | |
| `.Visible(p => ...)` | 动态显示（条件成立时显示；无 Visible 规则默认显示） |
| `.Hidden(p => ...)` | 动态隐藏（条件成立时隐藏） |
| `.Hidden()` / `.Hidden(true)` | 静态隐藏 |
| `.Readonly(p => ...)` | 动态只读（条件成立时锁定；与静态 Readonly/ReadonlyOn* 取或） |
| `.Required(p => ...)` | 动态必填（条件成立时红星；与静态 Required 取或） |
| `.Disabled(p => ...)` | 动态禁用 |
| `.Alert(p => ..., "文案")` | 动态告警提示 |

支持的条件语法（配置期编译为 AST，前端响应式求值）：

```csharp
.Visible(p => p.InspectionType == InspectionType.OqcInsp)
.Readonly(p => p.Status == AuditStatus.Audited)
.Required(p => p.IsRework)
.Visible(p => p.Type == 1 || (p.IsActive && p.Qty > 10))
// PersistenceStatus 仅支持与 New 比较，自动改写为前端虚拟字段 __isNew
.Readonly(p => p.PersistenceStatus != PersistenceStatus.New)
```

不支持：嵌套属性（`p.Org.Code`）、方法调用、两侧都是属性的比较。非法表达式在 `Build()` 时直接抛错。

### 查询、关联与重算的唯一职责边界（CRITICAL）

不同场景只允许用对应机制，禁止混用或重复造轮子：

| 场景 | 唯一写法 | 禁止写法 |
|------|----------|----------|
| **显示 N:1 关联表字段**（并支持筛选、排序、导出） | 实体声明 `[Ref(nameof(User), nameof(User.UserName))] public partial string UserName { get; }`，PageView 直接 `BindProperty` | 禁止在 `OnFetchedAsync` 里用 `ids.Contains` 再查一次关联表 |
| **本行公式或基于路径投影字段二次计算** | 实体声明 `[Computed] public string Summary => ...` | 禁止在 `[Computed]` 里直接跨表读未加载的导航对象 |
| **列绑在外键/集合上，但表格和导出都要显示名称** | `.BindDataSource(...).AsLookup().DisplayFrom(p => p.NameProp)`（Excel 导出直接读取 `DisplayFrom` 属性） | 禁止在前端表格单独打显示补丁 |
| **向默认查询追加条件**（如左侧树选节点过滤） | 重写 `OnQuerying(query, filter, sp)`，直接 `return query.Where(...)`（可配 `View.UseFilterParameter("treeId")`） | 禁止在 `OnQuerying` 里先 `.ToList()` 拉出 Id 列表再 `ids.Contains` |
| **把前端查询条件换算后再进 SQL**（如本地时间转 UTC） | 重写 `OnFilterParsingAsync(filter, sp)` | 禁止为了改条件去重写 `FetchDataAsync` |
| **1:N 多行聚合成摘要文本 / 时区换算 / 读配置打标** | 重写 `OnFetchedAsync(items, sp)`（导出时按每批 ≤900 行调用） | 凡是 `RegisterRefProperty` 能表达的单值关联一律不准写进 `OnFetchedAsync` |
| **非单表查询**（如 1:1 缺省空桩、跨表 `NOT EXISTS` 扫描） | 重写 `FetchDataAsync(filter, sp)`，内部用 `LeftJoin` 或 `SqlFunc.Subqueryable<T>().NotAny()` | 禁止先拉全表到内存再用 `HashSet` / `Contains` 过滤 |

PageView 上没有保存钩子。同一个实体文件可能被多个插件软链接，PageView 上的东西只对其中一份 Type 生效。字段规则写实体属性特性，业务规则写实体类上的 `[BusinessRules(typeof(XxxRules))]`；写完之后的审计、清缓存、发通知写插件登记的 `ISaveMiddleware` / `IEntitySavedObserver`。见 `acl-plugin-entity-definition`「保存校验写在实体上，不写在 PageView」小节。

## 元数据隔离说明

`OnQuery` / `OnList` / `OnDetails` / `OnImport` 各自持有**独立的** `EntityPropertyMeta` 克隆。  
因此在 `OnQuery` 中写 `.SearchLike()` **不会**污染列表或表单上的同名字段。

## 工具栏按钮分组

同一组命令收成一个下拉，出现在该组第一条命令的位置。`InGroup` 和 `AddGroup` 谁先谁后都可以。工具栏配置结束时核对：分组没声明、分组里没有命令、分组编码重复，都会直接失败。权限滤掉一组里的全部命令后，这个下拉不出现。组标题走页面文案翻译。`AddExportCommand()` 自己登记导出分组和三个导出命令（选中、筛选全量、当前页），共用导出权限。详情页不显示这些导出命令。

```csharp
View.ConfigureToolbar(toolbar =>
{
    toolbar.AddCreateCommand();
    toolbar.AddGroup("batch", "批量").HasIcon("fluent:layer-24-regular");
    toolbar.AddCommand<ArchiveHandler>("归档").InGroup("batch");
    toolbar.AddCommand<SyncHandler>("同步").InGroup("batch");
    toolbar.AddExportCommand();
});
```

## Excel 导入

工具栏 `AddImportCommand()` 即可下载模板、预览、导入。通用导入只写**当前实体主表**，不写子表。

- 不写 `OnImport()`：列 = `OnDetails()` 里可写标量（排除只读、新增只读、密码、图片、审计字段）
- 要换列：重写 `OnImport()`，只 `BindProperty` 允许导入的字段；`.Required()` 表示导入必填
- 校验与表单共用实体上的字段特性和 `[BusinessRules]`
- 已有记录要改不要报重复：`OnImport()` 里写 `View.UpdateExisting(p => p.Code)`，括号里写哪列就按哪列找已有记录（写 `p.Name` 就按名称）。找到就修改、找不到就新增；同一文件里这列重复时后面的行覆盖前面的。写多次表示几列都相同才算同一条。不写则只新增。匹配列应当是唯一的，否则库里有多条同值时只改其中一条
- 下载现成模板：`View.UseImportTemplate("供应商导入模板.xlsx")`，文件放插件 `wwwroot/Templates/`；其它语言放 `wwwroot/Templates/en-US/` 同名文件，没有就用默认那份。上传仍按 `BindProperty` 解析，模板表头要和它对上
- 主从/多 Sheet：不要 `AddImportCommand()`，自己 `AddCommand<THandler>("导入")`

```csharp
protected override void OnImport()
{
    View.BindProperty(p => p.Code).Header("供应商编码").Required();
    View.BindProperty(p => p.Name).Header("供应商名称").Required();
}

protected override void OnGlobal()
{
    View.ConfigureToolbar(t =>
    {
        t.AddCreateCommand();
        t.AddSaveCommand();
        t.AddDeleteCommand();
        t.AddExportCommand();
        t.AddCommand<YourMultiSheetImportHandler>("导入");
    });
}
```

## Lookup 绑定与回填约定

统一通过 `.BindDataSource<TSource>()`（或 `.BindDataSource("Key")`）返回 `SelectionBuilder` 配置，只抄写需要快照的可写字段：

```csharp
View.BindProperty(p => p.AlgorithmClassName).Header("编码段").Required()
    .BindDataSource<NumberSegmentDataSource>().AsLookup()
    .DisplayFrom(p => p.AlgorithmName!)
    .Fill<NumberSegmentOption>(fill => fill
        .Set(p => p.AlgorithmName, r => r.Name)
        .Set(p => p.SegmentKind, r => r.SegmentKind));
```

## 页面编辑模式与工具栏匹配（大模型编码守则）

创建或修改 `PageView` 时，通过 `View.SetEditMode(EditMode mode)` 选择**本页新增/修改怎么打开**（默认 `EditMode.Inline`）。表单字段始终是本页 `OnDetails`（行内除外，行内改 `OnList` 列）。

1. **纯扁平快速录入表（默认，无需显式调用）**：
   - 默认即为 `EditMode.Inline`。工具栏配置 `toolbar.AddCreateCommand(); toolbar.AddSaveCommand();`
   - **严禁矛盾**：严禁配置了行内编辑，却在 `OnList()` 中把大部分列链式标记为 `.Readonly()`，导致行内根本无法编辑。
2. **普通档案 / 弹窗录入**：
   - 必须显式 `View.SetEditMode(EditMode.Dialog);`，并重写 `OnDetails()`。
   - 工具栏必须配齐【修改】按钮：`toolbar.AddCreateCommand(); toolbar.AddEditCommand(); toolbar.AddDeleteCommand();`
   - 不得遗漏 `AddEditCommand()`，否则页面无法从工具栏进入修改。
3. **页签录入**：
   - 声明 `View.SetEditMode(EditMode.Tab);`。新增/修改在新页签打开**本页**，画本页 `OnDetails`（与弹窗同一套字段）。
   - 另一个按钮要打开**另一张**审核壳/单据：写 `ContentView` + `CommandResult.Open`，见 `acl-plugin-viewcode-part`。列表新增/修改一律写 `OnDetails`。
4. **列表必须显式配置默认排序**：
   - 在 `OnList()` 中显式使用 `View.OrderBy(...)` 声明业务默认排序：
     ```csharp
     protected override void OnList()
     {
         View.OrderBy(p => p.SortOrder).OrderBy(p => p.Code);
         // ...
     }
     ```
   - 严禁在任何手写 SQL、排序条件拼接中包含数据库特定方言（如 MySQL 反引号 `` ` ``），必须保持标准属性名以保证多数据库兼容。

## 行内计算与条件样式

改格子自动算结果、整行/单元格变色：见独立 skill **`acl-plugin-inline-calc-style`**  
（`BindComputed`、`WithClientScript`/`onCellChange`、`AddRowStyleRule`、`StyleWhen`、保存重算）。

## 同实体多套子表 UI

一份子表数据、两套列/权限：再写一个 `PageView<同一实体>`，**不要**拆表、也不要在一个 View 里猜父页面。

1. 默认页（ViewCode = 实体名）：化验可编、可挂计算。父页只 `BindChildProperty`，不写 `UseView`。
2. 备用页：显式 `View.ViewCode("...")`（**不得等于实体名**，否则会抢走 `/api/meta/{实体名}/ui`），需要免进页权时 `View.Silent()`。
3. 父页挂槽：`View.BindChildProperty(p => p.DetailList).UseView<备用页>()`（或 `UseViewCode("...")`）。CRUD 仍走子实体名。

`Silent` 不是 Layout 的 Part 槽，也不表示表单页。子表「新增」若是从目录选择而不是插空行，见下方与 `acl-plugin-dialog-commands`。

## 普通子表 vs 附加子表

按「这条记录归谁管」选写法，不按界面要不要显示选：

| 子表 | 写法 | 弹窗 | 保存 |
|---|---|---|---|
| 父记录的一部分（订单明细、编码段） | `BindChildProperty(p => p.Details)` | 显示 | 随父保存 |
| 同上，但弹窗只用来快速新增/修改父记录 | `BindChildProperty(p => p.Details).HideInDialog()` | 不显示 | 随父保存 |
| 别的对象，只是列在父记录下面（角色下的用户、模块下的接口） | `AttachChild<TChild>("Members", nameof(TChild.RoleId))` | 永不显示 | 子表页自己存 |

- 附加子表不需要父实体上有列表属性，关系写在子实体的外键和 `[Ref]` 列上。Layout 用 `.Child("Members")` 引用。
- 父实体上已有 `[Children(Aggregate = false)]` 导航（服务端真在读，如 `SysModule.PageViews`）时写 `AttachChild(p => p.PageViews)`，按子实体的 `[ParentId]` 过滤。
- `parentField` 多数是子表外键，条件为「该字段 = 当前行 Id」。关联键不是 Id 时（如 `SysUserOrg.OrgId` 存组织编码），传过滤参数名，子表页用 `UseFilterParameter` + `OnQuerying` 把行 Id 换成编码：
  ```csharp
  View.AttachChild<SysUserOrg>("Users", SysOrgUserPageView.OrgRowParameter)
      .Header("用户").UseView<SysOrgUserPageView>();
  // SysOrgUserPageView：View.UseFilterParameter("OrgRowId"); OnQuerying 里按行 Id 取 OrgCode 再过滤
  ```
- 不要为了挂页签在父实体上加 `[Children(Aggregate = false)]` 列表。
- 同名子表不能既 `BindChildProperty` 又 `AttachChild`，构建时报错。
- `EntityFormModal` 只渲染/加载/提交 `dialogChildren`：元数据里 `attached`（AttachChild）或 `hideInDialog`（`.HideInDialog()`）为真的子表一律排除；前端谓词名是 `childExcludedFromDialog`（不要写成只看 HideInDialog）。

## 子表新增：空行 vs 选目录

| 要做什么 | 工具栏 | 不要 |
|---|---|---|
| 插一条空白明细 | `AddCreateCommand()` | |
| 打开选择弹窗，按所选维护生成明细 | `AddCommand<Handler>().RequireParent().BindDataSource<TSource>()` + `createLinkAppendCommand`，见 `acl-plugin-lookup-picker` | 用 `AddCreateCommand`；每种实体各写一个选择弹窗 |

未选主表时 `.RequireParent()` 禁用按钮（前端读 `requireParent` + `parentId`）。

## 底层原理（给框架维护者）

`PageView<T>` 继承自 `PageViewConfig<T>`，UI 扫描器（`MetadataController` 与 `PageViewLocator`）通过反射检查基类链时自动发现。  
`Build()` 产出 `EntityViewMeta`，前端通过 `GET /api/meta/{ViewCode或实体名}/ui` 消费。显式 `ViewCode` 优先。


