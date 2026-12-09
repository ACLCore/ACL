---
name: acl-plugin-lookup-ui
description: ACLPlugins 框架中表单与表格选择器（BindDataSource、AsLookup、AsCascader、AsDropdown、DisplayFrom、Fill、DataSource<T>、TreeDataSource<T>）的绑定与开发规范。命令里多选物料、供应商、用户用 openSelectionDialog / createLinkAppendCommand（context.select），见 acl-plugin-lookup-picker。
---

# ACLPlugins Lookup / Cascader / DataSource 开发规范

## 1. 核心契约（CRITICAL）

所有弹窗选择器（`AsLookup`）、树形级联（`AsCascader`）、数据源下拉（`AsDropdown`）统一走 **`BindDataSource` + `FieldDataSource<TResult>`** 管道。

- **数据源 (`FieldDataSource<TResult>`)**：返回公开 DTO（严禁直接返回 `ManagedEntity`），声明 `ValueField`（落库值字段）与 `DisplayField`（展示文案字段）。
- **页面绑定 (`BindDataSource`)**：在 `PageView` 中通过 `View.BindProperty(p => p.Prop).BindDataSource<TSource>()` 或 `.BindDataSource("Key")` 绑定。
- **展示与导出 (`DisplayFrom`)**：当列绑在外键或集合属性上、且实体已有对应的展示属性（如 `[Ref(nameof(Nav), nameof(Nav.Field))]` 路径投影或 `OnFetchedAsync` 填入的 `OrganizationNames`、`TypeName`）时，声明 `.DisplayFrom(p => p.DisplayProp)`。前端表格和后端 Excel 导出都会直接读取 `DisplayFrom` 指向的属性。

## 2. PageView 中的标准绑定写法

### 2.1 单选 Lookup 与级联回填 (`Fill`)
```csharp
View.BindProperty(p => p.AlgorithmClassName).Header("编码段").Required()
    .BindDataSource<NumberSegmentDataSource>().AsLookup()
    .DisplayFrom(p => p.AlgorithmName!)
    .Fill<NumberSegmentOption>(fill => fill
        .Set(p => p.ParamSpecs, r => r.ParamSpecs)
        .Set(p => p.AlgorithmName, r => r.Name));
```
- `Fill` 中 `Set(target, source)` 第一个参数是**当前实体的可写属性**，第二个参数是**数据源 DTO 的属性**。只在需要快照时才 `Fill`，普通外键展示用 `[Ref(nameof(Nav), nameof(Nav.Field))]` + `DisplayFrom`。

### 2.2 带联动参数或常量参数的 Lookup / Cascader
```csharp
// 依赖本行其他字段：DependsOn + Parameter(name, row => row.Field)
View.BindProperty(p => p.Scopes).Header("数据范围")
    .DependsOn(p => p.OrgId)
    .BindDataSource<OrganizationScopeDataSource>().AsLookup()
    .MatchBy(row => row.NodeCode)
    .DisplayFrom(row => row.ScopeNames)
    .Parameter("orgId", row => row.OrgId);

// 传固定常量参数：Parameter(name, constant)
View.BindProperty(p => p.OrgType).Header("组织类型")
    .BindDataSource("TaxonomyTerm.ByCode").AsLookup()
    .Parameter("taxonomyCode", "OrgHierarchy");

// 树形级联且只允许选末级叶子节点
View.BindProperty(p => p.CategoryId).Header("物料分类")
    .BindDataSource<MItemCategoryDataSource>().AsCascader()
    .MustBeLeaf();
```

### 2.3 多选存储 (`Multiple` / `StoreAsDelimitedText`)
- 绑在子集合属性上：`SelectionCollectionBinding` 自动识别集合并按 `.MatchBy(child => child.Key)` 读写。
- 绑在逗号分隔的字符串属性上：链式调用 `.StoreAsDelimitedText(",")`。

## 3. 编写数据源 (`DataSource<TResult>` / `TreeDataSource<TResult>`)

### 3.1 数据库分页查询数据源 (`DataSource<TResult>`)
继承 `DataSource<TResult>`，标注 `[DataSource("Key")]`。**不要在 `BuildQueryAsync` 里写 `Skip`/`Take`**，分页和已选值精确回显（`Purpose == QueryPurpose.SelectedValues`）由基类统一接管：

```csharp
public sealed class WorkshopOption
{
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
}

[DataSource("FactoryWorkshop")]
public sealed class WorkshopDataSource : DataSource<WorkshopOption>
{
    public override string Title => "选择车间";
    public override string ValueField => nameof(WorkshopOption.Code);
    public override string DisplayField => nameof(WorkshopOption.Name);

    protected override void BuildColumns(DataSourceColumns<WorkshopOption> columns)
    {
        columns.Add(row => row.Code).Header("编码").Width(140);
        columns.Add(row => row.Name).Header("名称");
    }

    protected override void BuildSearchFields(QueryFields<WorkshopOption> query)
    {
        query.Add(row => row.Code).Header("编码").SearchLike();
        query.Add(row => row.Name).Header("名称").SearchLike();
    }

    protected override async Task<ISugarQueryable<WorkshopOption>> BuildQueryAsync(DataSourceContext context)
    {
        var db = context.GetRequiredService<ISqlSugarClient>();
        return db.Queryable<FactoryOrgRow>()
            .Where(row => !row.IsDeleted && row.IsEnabled)
            .Select(row => new WorkshopOption
            {
                Code = row.OrgCode,
                Name = row.OrgName
            });
    }
}
```

### 3.2 接收参数的内存/自定义数据源 (`FieldDataSource<TResult>`)
不走单表 `ISugarQueryable` 时直接继承 `FieldDataSource<TResult>`，重写 `DefineParameters` 和 `LoadRowsAsync(DataSourceContext context)`：
- 当 `context.Purpose == QueryPurpose.SelectedValues` 时，用 `context.SelectedKeys<TKey>()` 按 `keys.Contains(...)` 精确返回已选行；
- 当 `context.HasKeyword(out var keyword)` 时，按关键字过滤候选行。

### 3.3 树形数据源 (`TreeDataSource<TResult>`)
继承 `TreeDataSource<TResult>`，指定 `NodeField`、`ParentField` 和 `BuildTreeAsync(DataSourceContext context)`（可选 `LeafField`、`MaxNodes`），用于 `AsCascader()` 或树形弹窗选择。

## 4. 工具栏命令多选弹窗

表单字段和表格单元格用上面的 `BindDataSource`。若工具栏按钮需要弹出选择框一次勾选多行追加到子表，使用 `createLinkAppendCommand`（`context.select`）或 `openSelectionDialog` 并配合命令上的 `.BindDataSource(...)`，详见独立 skill **`acl-plugin-lookup-picker`**。
