---
name: acl-plugin-acltable-blazor
description: ACLPlugins Blazor 自定义页如何挂 AclTable：列定义、选中行、行内编辑、操作按钮、分页、刷新数据。当在 .razor 里写表格、AclTable、AclTableColumn、SetDataAsync 时使用。
---

# Blazor 使用 AclTable

只用于 Blazor 自定义页（`@page` + `AclTable<TItem>`）。实体 `PageView<T>` 列表不要用这个组件。

命名空间：`ACLPlugins.Core.Components`，程序集在 `ACLPlugins.UI.Web`，插件工程要引用它。

## 1. 挂上表格

```razor
@using ACLPlugins.Core.Components

<AclTable @ref="_table"
          TItem="MyRow"
          Items="@_rows"
          Columns="@_columns"
          @bind-SelectedRow="_selected"
          KeyField="id"
          Height="100%"
          ShowPager="true"
          PageSize="25"
          OnCellChange="OnCellChange"
          OnRowAction="OnRowAction">
    <Toolbar>
        @* 可选 *@
    </Toolbar>
</AclTable>
```

```csharp
private AclTable<MyRow>? _table;
private List<MyRow> _rows = new();
private MyRow? _selected;
private List<AclTableColumn> _columns = new();
```

| 参数 | 作用 |
|------|------|
| `Items` / `Columns` | 行数据、列定义 |
| `KeyField` | 主键属性名，默认 `id`。long 雪花 ID 当字符串用 |
| `SelectedRow` | 单击选中行；主从表在 `SelectedRowChanged` 里加载从表 |
| `Height` | 外框高度，默认 `100%` |
| `ShowPager` / `PageIndex` / `PageSize` / `PageSizes` | 分页。`ServerTotal = -1`（默认）对当前 `Items` 前端分页；服务端分页设总行数并处理 `OnPageChange` |
| `Loading` | 加载中 |
| `RowDrag` | 行拖拽，配合 `OnRowDragEnd` |
| `TreeConfig` | 树形表格（`AclTableTreeConfig`）。`Transform=true` 时扁平 `parentId` 转树；嵌套数据用 `children` |
| `Toolbar` | 表上方工具条 |

单击选中，双击进入单元格编辑。

### 树形表格（TreeGrid）

```csharp
_columns = new List<AclTableColumn>
{
    new() { Field = "name", Title = "名称", TreeNode = true, Width = 220 },
    new() { Field = "code", Title = "编号", Width = 120 }
};

// 扁平 parentId（库表常见）：RootParentValue 入表前归一为 null，不会原样传给 vxe；
// 保存写回前应再映射为 RootParentValue（PageListView 已处理；Blazor 自定义保存需自行还原）
TreeConfig = new AclTableTreeConfig
{
    Transform = true,
    ParentField = "parentId",
    RootParentValue = "0",
    Line = true,
    Indent = 16
};
ShowPager = false; // transform 树不要前端切片分页
RowDrag = false;   // 与 TreeGrid 互斥（AclTable 在 tree 开启时会忽略拖拽）
```

嵌套 `children` 时：`Transform = false`（默认），可保留顶层分页。展开事件：`OnToggleTreeExpand`。

## 2. 列

`Field` 对应行对象属性（JSON 为 camelCase）。`Type = "seq"` 是序号列，不要设 `Field`。

多列操作按钮时 `Field` 必须互不相同，不要都写成 `"actions"`。

```csharp
_columns = new List<AclTableColumn>
{
    new() { Type = "seq", Title = "序号", Width = 46 },
    new() { Field = "code", Title = "编号", Width = 140, Sortable = true, Template = "input" },
    new() { Field = "status", Title = "状态", Width = 100, Template = "select", Options = new()
    {
        new("启用", 1),
        new("停用", 0)
    }},
    new() { Field = "qty", Title = "数量", Width = 80, Template = "number", Min = 0, Max = 9999 },
    new() { Field = "enabled", Title = "启用", Width = 70, Template = "checkbox" },
    new() { Field = "example", Title = "示例", Template = "code" },
    new() { Field = "kindName", Title = "类型", Width = 90, Template = "tag" },
    new()
    {
        Field = "rowActions",
        Title = "操作",
        Width = 80,
        Template = "actions",
        Actions = new()
        {
            new() { Action = "delete", Text = "删除", Type = "danger" }
        }
    }
};
```

| Template | 列上还要配 |
|----------|------------|
| （空） | 只读文本 |
| `code` / `tag` | 只读展示 |
| `input` | 可 `Placeholder` |
| `number` | `Min` / `Max` |
| `select` | `Options`（`AclTableOption`） |
| `checkbox` | 布尔 |
| `actions` | `Actions`（`AclTableActionButton`） |
| `custom` | `CellComponent`（插件 Vue 地址，如 `/_content/程序集名/vue-components/Xxx.vue`） |

`AclTableActionButton`：`Action` 会原样出现在 `OnRowAction`；`Type` 为 `primary` / `danger` / `icon`；`DisableCondition` 为 `first` / `last` 或属性名。

## 3. 事件

用 `AclJsonDefaults.JsInteropOptions` 把 `RowJson` 反序列化回 `TItem`。Id 保持字符串，不要转 `long` / `int`。

```csharp
private void OnCellChange(AclCellChangeEvent evt)
{
    var row = JsonSerializer.Deserialize<MyRow>(evt.RowJson, AclJsonDefaults.JsInteropOptions);
    if (row == null) return;
    // evt.Field、evt.Value、evt.RowIndex
}

private async Task OnRowAction(AclRowActionEvent evt)
{
    if (evt.Action == "delete") { /* evt.RowIndex */ }
    await _table!.SetDataAsync(_rows);
}
```

| 事件 | 载荷 |
|------|------|
| `SelectedRowChanged` | `TItem?` |
| `OnCellChange` | `Field`、`RowJson`、`Value`、`RowIndex` |
| `OnRowAction` | `Action`、`RowJson`、`RowIndex` |
| `OnSortChange` | `Field`、`Order` |
| `OnPageChange` | `CurrentPage`、`PageSize` |
| `OnRowDragEnd` | `RowsJson`（拖完后的行数组） |

## 4. 改完列表要刷新

原地改 `List<T>` 再 `StateHasChanged()`，表格不会更新。改完调用：

```csharp
await _table.SetDataAsync(_rows, _selected?.Id.ToString());
```

换成新的 `List<T>` 赋给 `Items` 会自动推下去，不必再调 `SetDataAsync`。
