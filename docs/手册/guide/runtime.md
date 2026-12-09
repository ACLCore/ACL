---
title: 运行原理
description: ShellBuilder 旁路构建、CollectibleALC、元数据扫描与请求分发。
outline: [2, 3]
---

# 运行原理

业务插件不会在编译期链进宿主。宿主进程是 `ACLPlugins.Host`。运行期由 `ShellBuilder` 从 `plugins/` 把插件装进 `CollectibleAssemblyLoadContext`，再构建独立的 `IServiceProvider` 与路由表。这叫代际容器（**Shell Generation**）。

热插拔时若直接改正在处理请求的 DI 容器和全局路由表，并发请求会读到半初始化状态；构建失败还会污染主进程。`ShellBuilder.BuildAsync` 在旁路建一整代新的 `ShellContext`。只有插件加载、容器构建、视图扫描、选择器校验、模块初始化全部成功，才原子切换当前活动 Shell。任一步抛异常，`finally` 立刻释放新容器并对本次 ALC 调用 `Unload()`；线上流量继续由上一代 Shell 承接。

## 1. Shell 构建流水线（`ShellBuilder.BuildAsync`）

```mermaid
sequenceDiagram
  participant Host as ShellHost
  participant Builder as ShellBuilder
  participant ALC as CollectibleALC
  participant DI as Shell ServiceCollection
  participant Router as DefaultServiceRouter
  Host->>Builder: ComputePluginFingerprint() 校验目录指纹
  Host->>Builder: BuildAsync(generation, isFirstShell)
  Builder->>ALC: 加载未停用的 plugins/{Name}/ACLPlugins.{Name}.dll
  Builder->>Builder: PluginDependencyResolver.ResolveAndSort() 拓扑排序
  Builder->>DI: 执行各插件 ModuleStartup.ConfigureServices(services)
  Builder->>DI: AddCommandHandlers / AddDataSources / MetadataBootstrapper.InitializeAssembly
  Builder->>DI: BuildServiceProvider()
  Builder->>Router: 注册内置端点（DataOperations / Command / TableConfig）与插件 ApiEndpoint
  Builder->>DI: viewConfigRegistry.ScanAssembly() 扫描全部 PageView<T>
  Builder->>DI: DataSourceRegistry.ValidateBindings() 校验选择器与命令绑定
  Builder->>DI: 按 Manifest.Order 执行 ShellModuleConfigurator.ConfigureAsync
  Builder-->>Host: 返回 ShellContext，原子替换 CurrentShell
```

### 各阶段底层执行细节

| 阶段 | 核心执行类 / 方法 | 底层行为与失败保护 |
|---|---|---|
| **1. 指纹计算** | `ShellBuilder.ComputePluginFingerprint()` | 遍历 `plugins/` 下非内部目录（忽略 `.history` / `.temp_` / `.trash`），读取 `disabled-plugins` 状态，对启用插件的入口 DLL 计算文件 Hash。指纹未变时跳过重复构建 |
| **2. 程序集加载** | `IPluginAssemblyLoader.LoadFromPath` | 按 `ACLPlugins.{Name}.dll`（或 `{Name}.dll`）定位入口程序集，载入 `CollectibleAssemblyLoadContext`，提取 `[assembly: Manifest]` 元数据并加载同目录 `config.json` 的 `PluginStartupOptions` |
| **3. 依赖拓扑排序** | `PluginDependencyResolver.ResolveAndSort` | 按 `Manifest.Dependencies` 与 `Manifest.Order` 进行拓扑排序；缺失前置依赖或存在环路时拒绝激活该插件 |
| **4. 服务与元数据注册** | `ModuleStartup.ConfigureServices` | 依次调用插件的 `ConfigureServices`；随后自动调用：`services.AddCommandHandlers(asm)`、`DataSourceServices.AddDataSources(services, asm)`、`MetadataBootstrapper.InitializeAssembly(asm)`（触发实体静态构造函数完成 `P<T>.Register*` 属性注册） |
| **5. 视图与路由扫描** | `IGridLayoutRegistry.ScanAssembly` / `PluginRouteScanner.ScanAssembly` | 构建 `ServiceProvider` 后，扫描所有 `PageView<T>` / `PageViewConfig<T>` 存入视图注册表；扫描所有 `ApiEndpoint` 派生类写入本代独立的 `DefaultServiceRouter` |
| **6. 启动前契约強校验** | `DataSourceRegistry.ValidateBindings` | 在切换流量前，静态校验所有 `PageView` 字段绑定的 `DataSource` Key、参数名、`ValueField`/`DisplayField` 是否真实存在。契约不匹配直接使本代构建失败，杜绝带病上线 |
| **7. 模块启动与目录同步** | `ShellModuleConfigurator.ConfigureAsync` | 按 `Order` 升序调用 `ModuleStartup.Configure(sp)`：`startup.initTables == true` 时处理结构。表名、列名、索引名的大小写按配置 Database:IdentifierCase（Upper、U 或 Lower、L，没写时用大写）。没有的表新建并建索引。已经有的表补缺的列，并补上 `[NotDuplicate]` 声明的唯一索引（同组多列是一条联合唯一索引）；其它索引不补，不改列的类型。`menu.autoRegisterMenus == true` 时把 `IMenuRegistrar` 幂等合并进 `SYS_MENU`；`startup.syncCatalog == true` 时同步 `SysModule` 权限与 `[AiTool]` 目录 |

## 2. 请求进入宿主后的分发链路

```text
HTTP Request
 ├─ 1. 静态资源 (/_content/{AssemblyName}/**)
 │     └─ StaticFileMiddleware 映射至 plugins/{Name}/wwwroot/ 或 RCL 嵌入式资源
 ├─ 2. 插件与网关 API (/api/**)
 │     └─ PluginRoutingMiddleware
 │         ├─ 生成/透传 AclTrace.TraceId
 │         ├─ UseRequestLocalization 解析 .AspNetCore.Culture（设置 CurrentUICulture）
 │         ├─ Cookie / JWT 身份认证，填充 ICurrentPrincipalAccessor
 │         └─ 转发至 CurrentShell.Router (DefaultServiceRouter)
 │             ├─ /api/data/{entity}/*    → DataEndpoint
 │             ├─ /api/command/execute    → CommandEndpoint → ICommandDispatcher
 │             ├─ /api/meta/{viewCode}/ui → MetadataController (输出 EntityViewMeta)
 │             └─ /api/{custom}/*         → 插件自定义 ApiEndpoint
 └─ 3. 页面路由 (/view/**, /ext/**, /**)
       └─ Blazor Server Circuit (CurrentShell 注入 AdditionalAssemblies)
           ├─ /view/{EntityName}              → EntityPage.razor → 挂载 Vue AclPageRenderer.vue
           ├─ /ext/{PluginName}/{*Path}       → ExtensionHost.razor → VueContainer / ReactContainer
           └─ @page "/custom-blazor"          → 直接渲染插件内 .razor 组件
```

## 3. 为什么插件工程严禁引用另一个插件的 DLL？

每个插件在 `ShellBuilder` 里由各自的 `CollectibleAssemblyLoadContext` 加载。如果插件 A 在 `.csproj` 里直接 `<ProjectReference>` 插件 B，并把 `ACLPlugins.B.dll` 复制到 `plugins/A/`，运行时内存会出现**两份不同 ALC 下的同名类型**（`Type` Identity 不相等）。结果是 DI 解析失败，或类型转换异常。

跨模块协作只允许两条路：

1. **共享数据模型**：双方在各自 `.csproj` 里用 `<Compile Include="..\..\ACL.SharedEntities\...\Xxx.cs" Link="..." />` 链接同一份实体源码。`EntityRegistry` 与 `DataOperations` 按实体名与类型统一调度。
2. **共享服务契约**：跨插件调用的接口（如 `IWorkflowManager`、`INotificationService`、`IQmsGateQuery`）下沉到 `Framework/ACLPlugins.*.Abstractions` 或 `ACLPlugins.Shared.Contracts`（由宿主默认 ALC 加载，全进程唯一）。
