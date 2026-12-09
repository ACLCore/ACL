---
title: 开发流程
description: Library / Book / BookCopy 接线：改哪些文件、完整代码、漏接线症状。
outline: [2, 3]
---

# 开发流程

全流程以「**图书馆（`Library`）**」插件下的「**图书（`Book`）**」主表与「**馆藏复本（`BookCopy`）**」子表为样板。

- **配方 A：在既有插件内加业务切片**（例如在 `Library` 内新增「借阅记录」）：与宿主插件同启停，共用 `Manifest` 与 `config.json`。完成接线点 1～4。
- **配方 B：新建独立一等插件**（例如从零建 `src/Modules/ACLPlugins.Library/`）：独立启停、打包版本与启动顺序。先按[插件](./plugin)备齐 6 个根目录工程文件并挂入 `src/ACLPlugins.slnx`，再完成接线点 1～5。

## 新增与修改文件总表

| # | 物理文件路径 | 类型 / 职责 | 所属层 |
|---|---|---|---|
| 1 | `ACL.SharedEntities/Library/Book.cs` | `Book : OrgEntity`（主表实体）与 `BookRules`（保存期校验规则） | 共享实体层 |
| 2 | `ACL.SharedEntities/Library/BookCopy.cs` | `BookCopy : BaseEntity`（1:N 从属子表实体） | 共享实体层 |
| 3 | `Modules/ACLPlugins.Library/ACLPlugins.Library.csproj` | 显式添加两条 `<Compile Include="..." Link="..." />` 软链接 | 插件工程 |
| 4 | `Modules/ACLPlugins.Library/Pages/BookPageView.cs` | `BookPageView : PageView<Book>` 主表视图与 `BookCopyPageView` 子表静默视图 | 插件视图层 |
| 5 | `Modules/ACLPlugins.Library/Pages/Lookups/BookDataSource.cs` | `BookDataSource : DataSource<BookOption>` 选择器数据源（供其他单据引用图书） | 插件数据源 |
| 6 | `Framework/ACLPlugins.Core/Plugins/CustomMenuCatalog.cs` | 新增菜单编码常量 `BookModuleCode` | 框架菜单目录 |
| 7 | `Modules/ACLPlugins.Library/LibraryMenuRegistrar.cs` | 实现 `IMenuRegistrar`，绑定路由 `/view/Book` 与权限码 `CMD.Library.Book.View` | 插件菜单层 |
| 8 | `Modules/ACLPlugins.Library/LibraryModule.cs` | 在 `ConfigureServices` 注册资源与菜单；在 `Configure` 调用 `InitTablesIfEnabled` | 插件启动入口 |

## 按序接线清单（缺一不可）

### 接线点 1：定义共享实体与业务规则（`ACL.SharedEntities`）

在 `ACL.SharedEntities/Library/Book.cs` 里定义主表与子表。主表继承 `OrgEntity`：自动带上 `OrgId`、`EnterpriseId`，并按当前会话组织隔离。子表继承 `BaseEntity`，用 `[ParentId]` 指向主表。

```csharp
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;

namespace ACL.SharedEntities
{
    [Table("LIB_BOOK")]
    [BusinessRules(typeof(BookRules))]
    public partial class Book : OrgEntity
    {
        [Required]
        [MaxLength(50)]
        [NotDuplicate]
        [Display(Name = "索书号", Description = "例如：TP311/42")]
        public partial string Code { get; set; }

        [Required]
        [MaxLength(200)]
        [Display(Name = "书名")]
        public partial string Name { get; set; }

        [ManagedProperty(DefaultValue = 1)]
        [Display(Name = "馆藏总册数")]
        public partial int TotalCopies { get; set; }

        // 1:N 聚合子表：只写 get，生成器自动注册为 P<Book>.RegisterChildren
        [Display(Name = "馆藏复本")]
        public partial List<BookCopy> Copies { get; }
    }

    [Table("LIB_BOOK_COPY")]
    public partial class BookCopy : BaseEntity
    {
        [ParentId]
        public partial long BookId { get; set; }

        public partial Book? Book { get; set; }

        [Required]
        [MaxLength(64)]
        [NotDuplicate]
        [Display(Name = "条码号")]
        public partial string Barcode { get; set; }

        [Ref(nameof(Book), nameof(Book.Name))]
        public partial string BookName { get; }
    }

    public static class BookRules
    {
        public static Task OnSavingAsync(Book entity, DataAction action, IServiceProvider sp)
        {
            if (action == DataAction.Delete) return Task.CompletedTask;
            if (entity.TotalCopies < 0)
            {
                throw new InvalidRequestException("图书 {0} 的馆藏总册数不能为负数。", entity.Code);
            }
            return Task.CompletedTask;
        }
    }
}
```

### 接线点 2：在插件 `.csproj` 中逐文件软链接实体

在 `Modules/ACLPlugins.Library/ACLPlugins.Library.csproj` 里按文件显式加 `<Compile Include Link>`：

```xml
<ItemGroup>
  <Compile Include="..\..\ACL.SharedEntities\Library\Book.cs"
           Link="SharedEntities\Library\Book.cs" />
  <Compile Include="..\..\ACL.SharedEntities\Library\BookCopy.cs"
           Link="SharedEntities\Library\BookCopy.cs" />
</ItemGroup>
```

::: danger 为什么严禁使用 `*.cs` 通配符或 `projitems`？
`ShellBuilder` 加载插件时会调用 `MetadataBootstrapper.InitializeAssembly(pluginAssembly)`，初始化该插件里包含的全部实体。若用 `**\*.cs` 把整个 `ACL.SharedEntities` 通配进每个插件，每个插件程序集都会生成全量实体的重复类型副本和静态元数据。
:::

### 接线点 3：编写主从 `PageView` 视图（`Pages/BookPageView.cs`）

```csharp
using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Library.Pages
{
    public class BookPageView : PageView<Book>
    {
        protected override void OnGlobal()
        {
            View.DomainName("图书");
            View.BindChildProperty(p => p.Copies)
                .Header("馆藏复本")
                .UseView<BookCopyPageView>();
            View.UseAttachments();
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.Code).Header("索书号");
            View.BindProperty(p => p.Name).Header("书名");
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.Code).Header("索书号").Width(140).ReadonlyOnUpdate().Required();
            View.BindProperty(p => p.Name).Header("书名").Width(240).Required();
            View.BindProperty(p => p.TotalCopies).Header("馆藏总册数").Width(120);
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.Code).Header("索书号").ReadonlyOnUpdate().Required();
            View.BindProperty(p => p.Name).Header("书名").Required();
            View.BindProperty(p => p.TotalCopies).Header("馆藏总册数");
        }
    }

    public class BookCopyPageView : PageView<BookCopy>
    {
        protected override void OnGlobal()
        {
            // 静默内嵌视图：不进侧栏菜单，权限跟随主页面 BookPageView
            View.Silent();
            View.DomainName("馆藏复本");
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.Barcode).Header("条码号").Width(180).Required();
            View.BindProperty(p => p.BookName).Header("所属书名").Width(220).Readonly();
        }
    }
}
```

### 接线点 4：登记资源、侧栏菜单与模块启动类

1. 在 `CustomMenuCatalog.cs` 中定义常量：

```csharp
public const string BookModuleCode = "sys.masterdata.book";
```

2. 在 `LibraryMenuRegistrar.cs` 中绑定路由与查看权限码：

```csharp
using System.Collections.Generic;
using ACLPlugins.Core;
using ACLPlugins.Security;

namespace ACLPlugins.Library
{
    public sealed class LibraryMenuRegistrar : IMenuRegistrar
    {
        public bool AutoRegisterMenus => true;

        public IEnumerable<MenuRegistration> GetMenus()
        {
            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.BookModuleCode,
                Title = "图书",
                ParentCode = CustomMenuCatalog.MasterDataRootCode,
                Path = "/view/Book",
                IconClass = "fluent:book-16-regular",
                PermissionCode = PermissionCodes.ForAction("Library", "Book", "View"),
                SortOrder = 10,
                AutoRegisterMenus = true
            };
        }
    }
}
```

3. 在 `LibraryModule.cs` 中完成 DI 注册与建表声明：

```csharp
using System;
using ACL.SharedEntities;
using ACLPlugins.Core;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Library
{
    public class LibraryModule : ModuleStartup
    {
        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IAppResourceProvider, LibraryAppResources>();
            AddMenuRegistrar<LibraryMenuRegistrar>(services);
        }

        public override void Configure(IServiceProvider serviceProvider)
        {
            // 仅当 plugins/Library/config.json 中 startup.initTables == true 时处理结构。规则见设计决定 0004：表名、列名、索引名的大小写按配置 Database:IdentifierCase（Upper、U 或 Lower、L，没写时用大写）。没有的表新建并建索引。已经有的表补缺的列，并补上 [NotDuplicate] 声明的唯一索引（同组多列是一条联合唯一索引）；其它索引不补，不改列的类型。
            InitTablesIfEnabled(serviceProvider, typeof(Book), typeof(BookCopy));
        }
    }
}
```

常见漏接线（编译通过但菜单/表没出来）：

- **库里没有 `LIB_BOOK` 表**：检查 `plugins/Library/config.json` 里 `startup.initTables` 是否为 `true`，以及 `LibraryModule.Configure` 是否把 `typeof(Book)` 传给了 `InitTablesIfEnabled`。
- **已有表缺了后加的列**：同样确认上面两项。下次启动会补上缺列。列类型变了不会自动改，开发库先删表再启动。
- **侧栏看不到「图书」菜单**：
  1. 检查 `LibraryModule.ConfigureServices` 是否调用了 `AddMenuRegistrar<LibraryMenuRegistrar>(services)`；
  2. 检查当前登录角色在「系统 → 访问控制 → 角色管理」中是否已勾选 `CMD.Library.Book.View`，且当前会话组织（`OrgId`）落在该角色的适用组织范围内。

### 接线点 5：编译投递与验证

执行 `dotnet build Modules/ACLPlugins.Library/ACLPlugins.Library.csproj`。工程内的 `CopyPlugin` 目标会把 `ACLPlugins.Library.dll`、`config.json` 与 `version.json` 复制到 `ACLPlugins.Host/plugins/Library/`。宿主启动（或热重载）后，访问 `/view/Book`。
