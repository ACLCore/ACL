---
title: 插件
description: 可贡献组件、Library 根目录 6 个入口文件与标准目录。
outline: [2, 3]
---

# 插件

业务模块在 ACLPlugins 里叫**插件**。宿主运行期加载 `plugins/{Name}/` 下的入口 DLL、附属配置和静态资源。

宿主工程不引用业务插件项目。业务插件之间也不互相引用。共用表结构集中在 `ACL.SharedEntities`。共用基础设施由框架层提供。

## 插件可贡献的组件

| 组件 | 声明类型 | 运行时效果 |
|---|---|---|
| 实体视图 | `PageView<T>` / `PageViewConfig<T>` | 注册元数据页面，默认路由 `/view/{ViewCode}` |
| 侧栏菜单 | `IMenuRegistrar` | 合并至系统菜单树，按查看权限对用户展示 |
| 工具栏命令 | `ICommandHandler` | 响应页面按钮触发的 `/api/command/execute` 请求 |
| 选择器数据源 | `DataSource<T>` / `TreeDataSource<T>` | 为弹窗选择、级联与下拉组件提供分页数据与回显 |
| 独立 HTTP 接口 | `ApiEndpoint` | 注册模块自定义路由与可选的 `[AiTool]` 工具 |
| 模块服务 | `ModuleStartup.ConfigureServices` | 注册本模块的领域服务与观察者 |
| 静态资源 | `wwwroot/` | 暴露命令脚本与自定义前端文件（`/_content/{程序集名}/...`） |

停用的插件在启动时跳过加载。不产生服务、路由、后台任务或菜单。

## 新建插件工程（以 Library 为例）

插件源码放在 `src/Modules/ACLPlugins.{Name}/`。新建独立业务插件时，工程根目录先备齐下面 6 个入口文件，再把项目加入 `src/ACLPlugins.slnx`：

```text
Modules/ACLPlugins.Library/
├── ACLPlugins.Library.csproj
├── Manifest.cs
├── LibraryModule.cs
├── LibraryAppResources.cs
├── config.json
├── version.json
├── LibraryMenuRegistrar.cs
└── Pages/
    └── BookPageView.cs
```

### 1. `ACLPlugins.Library.csproj`

用 `Microsoft.NET.Sdk.Razor`（目标框架 `net10.0`）。引用 `ACLPlugins.Core`（实体与 PageView）、`ACLPlugins.UI.Web`（Blazor 组件与框架静态资源）、`ACLPlugins.Data`、`ACLPlugins.Abstractions`；用内容引擎时再加 `ACLPlugins.Content`。前端脚本地址仍是 `/_content/ACLPlugins.Core/...`。用 `<Compile Include Link>` 按文件显式链接所需共享实体。禁止 `*.cs` 通配符，禁止 `projitems`。构建目标 `CopyPlugin` 把编译产物复制到宿主的 `plugins/Library/`。

```xml
<Project Sdk="Microsoft.NET.Sdk.Razor">

  <ItemGroup>
    <ProjectReference Include="../../ACLPlugins.Shared.Contracts/ACLPlugins.Shared.Contracts.csproj" />
    <ProjectReference Include="..\..\Framework\ACLPlugins.Core\ACLPlugins.Core.csproj" />
    <ProjectReference Include="..\..\Framework\ACLPlugins.UI.Web\ACLPlugins.UI.Web.csproj" />
    <ProjectReference Include="..\..\Framework\ACLPlugins.Data\ACLPlugins.Data.csproj" />
    <ProjectReference Include="..\..\Framework\ACLPlugins.Abstractions\ACLPlugins.Abstractions.csproj" />
    <!-- 用内容引擎时再加：Framework/ACLPlugins.Content/ACLPlugins.Content.csproj -->
  </ItemGroup>

  <ItemGroup>
    <Compile Include="..\..\ACL.SharedEntities\Library\Book.cs"
             Link="SharedEntities\Library\Book.cs" />
  </ItemGroup>

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>

  <Target Name="CopyPlugin" AfterTargets="Build">
    <MakeDir Directories="$(MSBuildThisFileDirectory)..\..\ACLPlugins.Host\plugins\Library\wwwroot" />
    <ItemGroup>
      <PluginWwwRoot Include="$(ProjectDir)wwwroot\**\*.*" />
      <PluginConfigs Include="$(ProjectDir)config.json;$(ProjectDir)version.json" Condition="Exists('$(ProjectDir)config.json')" />
    </ItemGroup>
    <Copy SourceFiles="@(PluginWwwRoot)" DestinationFolder="$(MSBuildThisFileDirectory)..\..\ACLPlugins.Host\plugins\Library\wwwroot\%(RecursiveDir)" Condition="Exists('$(ProjectDir)wwwroot')" />
    <Copy SourceFiles="@(PluginConfigs)" DestinationFolder="$(MSBuildThisFileDirectory)..\..\ACLPlugins.Host\plugins\Library" Condition="Exists('$(ProjectDir)config.json')" />
    <Copy SourceFiles="$(OutputPath)$(AssemblyName).dll" DestinationFolder="$(MSBuildThisFileDirectory)..\..\ACLPlugins.Host\plugins\Library" />
  </Target>

</Project>
```

### 2. `Manifest.cs`

声明程序集清单特性。`Id` 必须与插件部署子目录名一致。`Dependencies` 声明前置插件 `Id`。

```csharp
using ACLPlugins.Abstractions;

[assembly: Manifest(
    Id = "Library",
    Name = "图书馆",
    Description = "图书主数据管理",
    Author = "ACL Team",
    Version = "1.0.0",
    Order = 20
)]
```

### 3. `LibraryModule.cs`

继承 `ModuleStartup`。在 `ConfigureServices` 里注册资源提供者与菜单登记器。在 `Configure` 里调用 `InitTablesIfEnabled`：只有 `config.json` 中 `startup.initTables` 为 `true` 时才处理结构。表名、列名、索引名的大小写按配置 Database:IdentifierCase（Upper、U 或 Lower、L，没写时用大写）。没有的表新建并建索引。已经有的表补缺的列，并补上 `[NotDuplicate]` 声明的唯一索引（同组多列是一条联合唯一索引）；其它索引不补，不改列的类型。

```csharp
public class LibraryModule : ModuleStartup
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAppResourceProvider, LibraryAppResources>();
        AddMenuRegistrar<LibraryMenuRegistrar>(services);
    }

    public override void Configure(IServiceProvider serviceProvider)
    {
        InitTablesIfEnabled(serviceProvider, typeof(Book));
    }
}
```

### 4. `LibraryAppResources.cs`

实现 `IAppResourceProvider`。实体页面保持默认的 `PageType.MetaPage`，并指定 `EntityType`，供权限扫描与元数据关联。

```csharp
public class LibraryAppResources : IAppResourceProvider
{
    public IEnumerable<AppResource> GetResources()
    {
        yield return new AppResource
        {
            Code = "Book",
            Name = "图书",
            Category = "基础数据",
            EntityType = typeof(Book)
        };
    }
}
```

### 5. `config.json` 与 `version.json`

```json
{
  "startup": { "initTables": false, "syncCatalog": false },
  "menu": { "autoRegisterMenus": true }
}
```

```json
{ "version": "1.0.0", "buildTime": "" }
```

- `startup.initTables`：默认 `false`。首次在开发或新库环境建表时设为 `true`。
- `menu.autoRegisterMenus`：默认 `true`。启动时把 `IMenuRegistrar` 声明的菜单合并进 `SYS_MENU`。

### 6. 挂载解决方案

在 `src/ACLPlugins.slnx` 的 `/Modules/` 文件夹下加入该工程。不要在 `ACLPlugins.Host.csproj` 里加项目引用：

```xml
<Project Path="Modules/ACLPlugins.Library/ACLPlugins.Library.csproj" />
```

## 标准目录结构

| 目录 / 文件 | 职责说明 |
|---|---|
| `Pages/` | 存放 `PageView<T>` 视图定义；选择器数据源置于 `Pages/Lookups/` |
| `Services/` | 模块内部业务服务与种子数据服务 |
| `Controllers/` | 数据操作之外的自定义 `ApiEndpoint`（见 [API](./api)） |
| `Commands/` | `ICommandHandler` 命令处理器 |
| `Models/` | 模块内部 DTO 与视图模型（共享领域实体统一置于 `ACL.SharedEntities`） |
| `wwwroot/commands/` | 前端命令脚本，命名为 `{Action}Command.js` |
| `SKILL.md`（可选） | 运行时业务助手的多工具配合规约（见 [AI 能力](./ai)） |

运行时靠程序集反射发现 `PageView` 与 `DataSource`，不依赖子目录层级。单一主实体模块保持上述平铺结构。多个子领域的复合模块，可在顶层按业务特性划分子目录，子目录内再设 `Pages/` 与 `Services/`。
