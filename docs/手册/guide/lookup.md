---
title: 选择器与数据源
description: DataSource DTO、MergeTable、QueryPurpose 与 PageView 绑定。
outline: [2, 3]
---

# 选择器与数据源

弹窗表格选择（`AsLookup`）、树形级联（`AsCascader`）、动态下拉（`AsDropdown`）共用同一套后端引擎：`FieldDataSource<TResult>`。

数据源放在插件的 `Pages/Lookups/`。用 `[DataSource("Key")]` 注册，统一走 `/api/data-sources/{key}/query`（定义元数据接口为 `GET /api/data-sources/{key}/definition`），并自动生成 `LOOKUP.{模块}.{Key}.Select` 权限码。

## 1. 数据源底层执行契约（`DataSource<TResult>`）

平铺分页数据源继承 `DataSource<TResult>`。树形数据源继承 `TreeDataSource<TResult>`。

::: danger 四个编译期 / 启动期硬性校验（违反直接抛 `InvalidOperationException`）
1. **禁止直接返回托管实体**：`TResult` 必须是纯 DTO。若 `typeof(ManagedEntity).IsAssignableFrom(typeof(TResult))` 为 `true`，`CompileDefinition()` 直接抛 `Return a public DTO, not a managed entity.`。
2. **`ValueField` 类型限制**：`ValueField` 指向的属性只允许 `string`、`int`、`long` 或 `Guid`（及可空形式）。
3. **禁止在 `BuildQueryAsync` 中自行分页**：`DataSource<TResult>.LoadRowsAsync` 会检查 `query.QueryBuilder.Skip != null || query.QueryBuilder.Take != null`。非空就抛 `BuildQueryAsync must not apply paging; the data source runtime owns paging.`。
4. **候选键唯一且非空**：单页返回的 `ValueField` 转成字符串后，若有空值或重复值，抛 `Selection keys must be nonempty and unique.`。
:::

### 为什么 `DataSource<TResult>` 内部强制执行 `.MergeTable()`？

在 `DataSource<TResult>.LoadRowsAsync` 里，框架拿到子类 `BuildQueryAsync(context)` 返回的 `ISugarQueryable<TResult>` 后，会依次执行：

```csharp
query.QueryBuilder.OrderByValue = null;
query = query.MergeTable(); // 将投影包装为外层派生表 SELECT * FROM (...)
```

前端弹窗的列筛选、排序、以及按已选键回显（`QueryPurpose.SelectedValues`），都按 DTO `TResult` 的属性名建表达式。`.MergeTable()` 把底层多表 JOIN 与投影收成派生表后，外层过滤、排序和 `ToPageListAsync` 在五种数据库上都能安全跑，不会因为 SQL Server 派生表里带 `ORDER BY`、或投影列别名还没就绪而报错。

## 2. 编写平铺数据源（`DataSource<TResult>`）

```csharp
using ACL.SharedEntities;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.DataSources;
using SqlSugar;

namespace ACLPlugins.Library.Pages.Lookups;

public sealed class BookOption
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
}

[DataSource("LibraryBook")]
public sealed class BookDataSource : DataSource<BookOption>
{
    public override string Title => "选择图书";
    public override string ValueField => nameof(BookOption.Code);
    public override string DisplayField => nameof(BookOption.Name);

    protected override void DefineParameters(ParameterBuilder parameters)
    {
        // 声明可选或必选的上游级联参数
        parameters.Optional<long>("categoryId");
    }

    protected override void BuildSearchFields(QueryFields<BookOption> query)
    {
        query.BindProperty(r => r.Code).Header("索书号").SearchLike().EnableSearchOnEnter();
        query.BindProperty(r => r.Name).Header("书名").SearchLike().EnableSearchOnEnter();
    }

    protected override void BuildColumns(DataSourceColumns<BookOption> columns)
    {
        columns.Add(r => r.Code).Header("索书号").Width(140);
        columns.Add(r => r.Name).Header("书名").Width(220);
        columns.Add(r => r.CategoryName).Header("分类").Width(140);
    }

    protected override async Task<ISugarQueryable<BookOption>> BuildQueryAsync(DataSourceContext context)
    {
        // context.QueryAsync<T>() 已自动挂载软删除过滤与当前会话的组织数据范围
        var query = await context.QueryAsync<Book>();

        if (context.TryGetParameter<long>("categoryId", out var categoryId) && categoryId > 0)
        {
            query = query.Where(b => b.CategoryId == categoryId);
        }

        if (context.HasKeyword(out var keyword))
        {
            query = query.Where(b => b.Code.Contains(keyword) || b.Name.Contains(keyword));
        }

        return query.Select(b => new BookOption
        {
            Id = b.Id,
            Code = b.Code,
            Name = b.Name,
            CategoryName = b.Category.Name
        });
    }
}
```

### `QueryPurpose` 双模式运行机制

每次 `/api/data-sources/{key}/query` 请求都带 `Purpose` 枚举，复用同一个 `BuildQueryAsync`：

- **`QueryPurpose.Candidate`（候选分页列表）**：用户在弹窗或下拉里翻页搜索。框架叠 `BuildSearchFields` 过滤、排序，再调 `ToPageListAsync(pageIndex, pageSize)`。
- **`QueryPurpose.SelectedValues`（已选值精准回显）**：表单或单元格只有落库键、没有冗余名称列时，组件传入 `SelectedKeys`。框架生成 `WHERE ValueField IN (@keys)`，精准查出对应 DTO，并校验有没有返回未请求的键（`Resolve returned unrequested keys.`）。

## 3. 编写树形数据源（`TreeDataSource<TResult>`）

树形级联（`AsCascader`）或树形弹窗继承 `TreeDataSource<TResult>`，重写 `NodeField`、`ParentField` 与 `BuildTreeAsync`：

```csharp
[DataSource("BookCategoryTree")]
public sealed class BookCategoryTreeDataSource : TreeDataSource<BookCategoryNodeDto>
{
    public override string Title => "图书分类";
    public override string ValueField => nameof(BookCategoryNodeDto.Id);
    public override string DisplayField => nameof(BookCategoryNodeDto.Name);
    protected override string NodeField => nameof(BookCategoryNodeDto.Id);
    protected override string ParentField => nameof(BookCategoryNodeDto.ParentId);

    protected override async Task<IReadOnlyList<BookCategoryNodeDto>> BuildTreeAsync(DataSourceContext context)
    {
        var query = await context.QueryAsync<BookCategory>();
        return await query.Select(c => new BookCategoryNodeDto
        {
            Id = c.Id,
            ParentId = c.ParentId,
            Name = c.Name
        }).ToListAsync();
    }
}
```

`TreeTopology.Visible` 在内存里自动做三项检查与剪枝：

1. 节点总数超过 `MaxNodes`（默认 `5000`）时抛异常；
2. 检测父子引用环路（发现环路立刻抛 `Tree contains a cycle.`）；
3. 有搜索关键字时，保留命中节点及其全部祖先路径，让前端树能完整展开命中分支。

## 4. 在 `PageView` 中绑定选择器与联动

```csharp
// 1. 树形级联选择（限制只能选叶子节点）
View.BindProperty(p => p.CategoryId).Header("图书分类")
    .BindDataSource<BookCategoryTreeDataSource>().AsCascader()
    .MustBeLeaf()
    .DisplayFrom(p => p.CategoryName);

// 2. 依赖上游字段的弹窗选择（通过 .Parameter 声明上游依赖），并在选中后回填多个字段到当前行
View.BindProperty(p => p.BookCode).Header("图书")
    .BindDataSource<BookDataSource>().AsLookup()
    .Parameter("categoryId", row => row.CategoryId)
    .DisplayFrom(p => p.BookName)
    .Fill<BookOption>(f => f
        .Set(p => p.BookId, opt => opt.Id)
        .Set(p => p.BookName, opt => opt.Name));
```

- **启动期绑定校验**：Shell 构建时，`DataSourceRegistry.ValidateBindings` 会检查 `.Parameter("categoryId", ...)` 是否在 `BookDataSource.DefineParameters` 里声明过，以及 `.Fill` 映射的属性是否存在。
- **上游变更自动清空**：用户改同行 `CategoryId` 时，前端 `selectionDependencies.js` 会自动清空依赖它的 `BookCode`、`BookId` 与 `BookName`。
