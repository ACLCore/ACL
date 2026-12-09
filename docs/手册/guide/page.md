---
title: PageView
description: 流式 API、/api/meta/{ViewCode}/ui、查询栏、表格与主从保存。
outline: [2, 3]
---

# PageView

标准实体页继承 `PageView<T>`。只声明 UI、不需要查询期钩子时，可继承 `PageViewConfig<T>`。文件放在插件的 `Pages/` 目录。

## 1. `PageView<T>` 核心流式 API 速查

### 1.1 `View` 级全局配置（在 `OnGlobal()` 中调用）

| 方法签名 | 作用说明 |
|---|---|
| `View.DomainName("图书")` | 业务领域名。进页面标题、弹窗标题、导入导出文件名，并参与 PO 翻译 |
| `View.ViewCode("BookAudit")` | 显式视图编码。省略时默认等于实体名 `Book`；两个视图抢同一显式 `ViewCode`，构建期直接抛异常 |
| `View.SetEditMode(EditMode.Dialog)` | 编辑模式：`EditMode.Inline`（默认，双击单元格）、`EditMode.Dialog`（`EntityFormModal`）、`EditMode.Tab`（新页签） |
| `View.BindChildProperty(p => p.Copies).Header("馆藏复本").UseView<BookCopyPageView>()` | 绑定 1:N 子表页签；`.UseView<TView>()` 指定子表用哪套视图 |
| `View.EagerLoad(p => p.Copies)` | 列表查询时预加载的导航。未声明的导航在数据操作出线前会被 `Seal` 封成空 |
| `View.UseAttachments()` | 子表页签栏末尾自动挂「附件」页签（`AclAttachments.vue`） |
| `View.UsePageConfig(cfg => ...)` | 工具栏右上角「页面业务配置」齿轮。可注册单号规则 `RegisterNumberRule` 与业务参数 |
| `View.AddRowStyleRule(p => p.Stock < 0, "color: var(--acl-color-danger-text)")` | 整行条件样式。编译成前端表达式，每行实时求值 |
| `View.BindComputed(p => p.Diff, p => p.Actual - p.Plan)` | 行内算术联动。改源单元格立刻重算目标列 |
| `View.WithClientScript("/_content/.../RowCalc.js")` | 挂前端单元格脚本。导出 `onCellChange(ctx)`，处理复杂跨列/跨行公式 |
| `View.ConfigureToolbar(t => ...)` | 工具栏标准按钮（`AddCreateCommand` / `AddEditCommand` / `AddDeleteCommand` / `AddSaveCommand` / `AddExportCommand` / `AddImportCommand`）与自定义命令 `AddCommand<THandler>`。`AddGroup(code, label)` 声明下拉，`.InGroup(code)` 把命令收进去。`AddExportCommand()` 登记导出分组和三个导出命令 |
| `View.Silent()` | 静默视图。不进侧栏；权限跟宿主父页面。常见于内嵌子表或审核卡片 |

### 1.2 `BindProperty` 字段级链式 API（在 `OnQuery` / `OnList` / `OnDetails` 中调用）

| 链式方法 | 作用说明 |
|---|---|
| `.Header("索书号")` / `.Label("索书号")` | 列标题或表单字段标签 |
| `.Width(140)` / `.Width(140, minWidthPx: 80)` | 表格列宽（像素）与表单控件最大宽度 |
| `.FixColumn()` | 列固定在表格左侧 |
| `.Required()` | 必填。前端红星，提交前预检 |
| `.Readonly()` / `.ReadonlyOnUpdate()` / `.ReadonlyOnInsert()` | 全程只读 / 仅修改时只读（如编码：新增可填、保存后锁死）/ 仅新增时只读 |
| `.Info("说明文字", InfoPlacement.Top)` | 字段标签旁渲染 `ⓘ` 气泡 |
| `.ConfirmOnChange("确认修改？")` | 改该字段时二次确认 |
| `.AsDropdown()` / `.AsMemo()` / `.AsPassword()` / `.AsTime()` | 显式编辑器类型。枚举属性默认就是下拉框 |
| `.BindDataSource<TDataSource>().AsLookup()` / `.AsCascader()` | 绑定选择器。常配 `.DisplayFrom(p => p.Name)`、`.Parameter(...)`、`.Fill<TDto>(...)` |
| `.StyleWhen(p => p.IsOverdue, "color: var(--acl-color-danger-text)")` | 单元格条件样式。只作用当前列 |

## 2. 元数据协议与前端渲染管线

浏览器打开 `/view/Book` 时，Blazor `EntityPage.razor` 通过 `VueMountSession` 挂上 `/_content/ACLPlugins.Core/vue-components/views/AclPageRenderer.vue`。

```mermaid
flowchart TB
  Route["GET /view/Book"] --> Mount["EntityPage.razor 挂载 AclPageRenderer.vue"]
  Mount --> Meta["GET /api/meta/Book/ui<br/>返回 EntityViewMeta JSON（已执行 MetaTextLocalizer 翻译）"]
  Meta --> List["PageListView.vue（持有 tableData / dirtyRows / deletedRows 草稿状态）"]
  List --> QueryBar["PageQueryBar.vue<br/>遍历 uiConfig.queryProperties 渲染查询控件"]
  List --> Toolbar["PageToolbar.vue<br/>遍历 uiConfig.commands 渲染按钮并绑定 commandRunner"]
  List --> Table["AclTable.vue (vxe-table)<br/>遍历 uiConfig.listProperties 渲染列与行内编辑器"]
  List --> ChildTabs["PageChildTabs.vue<br/>当 selectedRowId 非空时递归挂载子表 AclPageRenderer"]
```

### `/api/meta/{ViewCode}/ui` 响应载荷结构（节选）

```json
{
  "isSuccess": true,
  "data": {
    "entityName": "Book",
    "viewCode": "Book",
    "domainName": "图书",
    "editMode": "Inline",
    "hasNumberRule": true,
    "queryProperties": [
      { "propertyName": "Code", "label": "索书号", "editorType": "Text", "searchOnEnter": true }
    ],
    "listProperties": [
      { "propertyName": "Code", "label": "索书号", "width": 140, "isRequired": true, "isReadonlyOnUpdate": true },
      { "propertyName": "CategoryId", "label": "分类", "editorType": "Lookup", "displayProperty": "CategoryName" }
    ],
    "detailProperties": [ ... ],
    "children": [
      { "propertyName": "Copies", "label": "馆藏复本", "childEntityName": "BookCopy", "parentField": "BookId", "viewCode": "BookCopy" }
    ],
    "commands": [ ... ]
  }
}
```

## 3. 查询栏（`PageQueryBar`）如何渲染与组装条件

`OnQuery()` 产出的 `queryProperties`，由 `PageQueryBar.vue` 消费。

1. **控件怎么选**：看 C# 属性类型和 `editorType`，自动挂 Fluent UI Web Component：
   - `string` / 数值 → `<fluent-text-input>`
   - `Enum` / `.AsDropdown()` → `<fluent-dropdown>`（选项来自 `uiConfig.enumOptions` 或 `/api/dict/get/{dictCode}`，首项固定 `-- 全部 --`）
   - `bool` / `bool?` → `<fluent-dropdown>`（`-- 全部 --` / `是` / `否`）
   - `Date` / `DateTime` → 原生日期框；`DateRange` / `DateTimeRange` → 双输入框（绑 `queryParams[prop + '_start']` 与 `queryParams[prop + '_end']`）
2. **条件怎么合并再发请求**：点「查询」时，`PageListView` 把查询栏的 `queryParams`、列头 `AclColumnFilter`、左侧 `FilterTree` 选中节点合成标准 DSL（例如 `contains(Code, 'TP') and CategoryId eq 1001`），再调 `loadEntityRows` 发 `GET /api/data/Book/list?pageIndex=1&pageSize=50&filter=...&orderBy=...&viewCode=Book`。

## 4. 表格（`AclTable`）如何渲染与分发单元格编辑器

`OnList()` 产出的 `listProperties` 进 `AclTable.vue`（底层是 `vxe-table`）。

1. **列怎么装**：
   - 第 1 列固定序号列 `col--seq`（`width: 50`）。开了树形表格 `TreeGrid` 时，展开箭头挂在序号列上。
   - `ShowCheckbox == true` 时，第 2 列固定复选框列 `col--checkbox`。
   - 再按 `listProperties` 顺序生成 `<vxe-column>`，并合并用户在 `/api/table-config` 里存的列宽、固定列、隐藏列。
2. **展示态与双击编辑态（`trigger: 'dblclick', mode: 'cell'`）**：
   - **非编辑态**：普通列直接出字段值。声明了 `.DisplayFrom(p => p.CategoryName)` 的外键列直接出 `row.categoryName`。这和后端 `[Ref]`、Excel 导出一致，前端不会再去查字典。
   - **双击进编辑**：`activeCellMethod` 先看 `isReadonly`、`isReadonlyOnUpdate`（旧行 `id` 已存在就锁）、`isReadonlyOnInsert`（新行锁）。允许编辑时按 `editorType` 挂 `<AclSelectionInput>`、`<AclCascader>`、`<AclFluentCheckbox>` 或原生输入框。
   - **值变了之后**：触发 `@cell-change`，顺序是：清空依赖该字段的下游选择器（`clearDependentSelections`）→ 跑 `BindComputed` → 调 `WithClientScript` 的 `onCellChange` → 把当前行记进未保存草稿。

## 5. 父子表格（Master-Detail 主从视图）

### 5.1 后端声明三要素

1. **主实体（`Book.cs`）**：聚合子表属性 `public partial List<BookCopy> Copies { get; }`。
2. **子实体（`BookCopy.cs`）**：父表外键 `[ParentId] public partial long BookId { get; set; }`。
3. **主视图与子视图**：
   - 子视图 `BookCopyPageView : PageView<BookCopy>` 在 `OnGlobal()` 里调 `View.Silent()`（内嵌，不进侧栏）。
   - 主视图 `BookPageView : PageView<Book>` 在 `OnGlobal()` 里调 `View.BindChildProperty(p => p.Copies).Header("馆藏复本")`。

### 5.2 前端主从门控与递归挂载

`PageListView` 与 `PageChildTabs.vue` 卡得很死：

1. **主记录门控（Master Selection Gate）**：
   - 主表没选中行（`selectedRowId == null`）时，`childPanelVisible` 为 `false`，下半区 DOM 不渲染，主表占满 `100%` 高度。
   - 点中某一行后，中间出现拖拽分隔条 `PageResizer.vue`，下半区挂 `PageChildTabs.vue`。
2. **递归复用 `AclPageRenderer`**：
   - `PageChildTabs` 给当前子页签再挂一个 `<AclPageRenderer :entity-name="'BookCopy'" :parent-id="selectedRowId" :parent-field="'BookId'" :parent-entity-name="'Book'" :suppress-child-panel="true" />`。
   - 子表发现 `parentField` 非空：藏掉顶部 `PageQueryBar`；每次请求 `/api/data/BookCopy/list` 强制拼 `BookId eq '{selectedRowId}'`。
   - `:suppress-child-panel="true"` 保证标准主从最多两层（主表 + 子表页签），同一屏不会无限堆孙子表。

### 5.3 主从草稿保护与同一事务保存

- **切换主行防丢草稿**：子表增删改都会向 `pendingChanges.js` 登记脏状态。子表还有未保存改动时，点另一条主记录会被拦住，先弹确认框；确认丢弃才切主行，取消就留在当前主行。
- **主从聚合提交**：点保存时，主表行与当前主行下的子表变更装成同一棵 JSON 聚合树提交。`DataOperations` 在同一个数据库事务里按序做：主表与子表的 `CMD.` 动作鉴权 → 主表落库 → 把主表 `Id` 填进新子行的 `BookId` → 子表增删改落库 → 跑 `[BusinessRules].OnAggregateSavedAsync`。

## 6. 查询期生命周期钩子

`PageView<T>` 有三个虚方法钩子。保存校验写在[实体](./entity)的 `[BusinessRules]` 里，不要写进 `PageView`：

```csharp
public class BookPageView : PageView<Book>
{
    // 1. 数据库查询前：拦截或追加服务端 LINQ 过滤条件
    protected override IQueryable<Book> OnQuerying(IQueryable<Book> query, string? filter, IServiceProvider sp)
    {
        return query.Where(x => x.TotalCopies >= 0);
    }

    // 2. 数据库查询返回后：批量组装聚合类的不落库列（严禁在此处二次查库回填已有 [Ref] 跨表引用属性的列）
    protected override Task OnFetchedAsync(IReadOnlyList<Book> items, IServiceProvider sp)
    {
        return Task.CompletedTask;
    }

    // 3. 保存校验前：按页面配置的 RegisterNumberRule 自动补齐空白单号
    protected override Task OnFillingAsync(Book entity, DataAction action, IServiceProvider sp)
    {
        return base.OnFillingAsync(entity, action, sp);
    }
}
```
