---
name: acl-plugin-new-module
description: ACLPlugins 框架中新建业务插件（Plugin Module）的标准开发规范与流程指南。当需要新建一个业务模块插件时，必须遵循此规范。
---

# ACLPlugins 新建业务插件开发规范

本文档定义了在 ACLPlugins 框架中新建一个标准业务插件模块的标准目录结构、配置文件规范以及核心注册流程。

## 0. 强制新建模块 6 大文件 Checklist (Mandatory File Checklist)

每次收到“新建业务插件/模块”需求时，**必须一次性创建并检查以下 6 个核心文件**，缺一不可：

- [ ] **1. `ACLPlugins.{ModuleName}.csproj`**（带有 `CopyPlugin` Target 与精准实体软链接）
- [ ] **2. `Manifest.cs`**（程序集特性 `[assembly: Manifest(Id, Name, Description, Author, Order, Dependencies)]` 元数据声明）
- [ ] **3. `{ModuleName}AppResources.cs`**（实现 `IAppResourceProvider` 接口，定义菜单图标、分类与路由）
- [ ] **4. `config.json`**（插件运行时环境配置：数据库连接字符串 ConnectionStrings、三方服务参数与业务开关）
- [ ] **5. `version.json`**（插件版本与构建控制文件）
- [ ] **6. `{ModuleName}Module.cs`**（继承 `ModuleStartup`，在 DI 中注册资源提供程序 `IAppResourceProvider`）

有 `[AiTool]` 且 Description 不够约束多步操作时，**另外**在插件根目录加一份运行时 `SKILL.md`（非强制 7 件套）。约定见 `acl-plugin-ai-copilot`。不要把业务手册写进 AiAssistant 的 `config.json`。

---

## 1. 物理目录结构规范

每个业务插件均放置在 `src/Modules/ACLPlugins.{ModuleName}/` 目录下（完整目录职责与命名约定以 `acl-plugin-directory-conventions` 为单一事实源）：

```
src/Modules/ACLPlugins.{ModuleName}/
├── ACLPlugins.{ModuleName}.csproj    # 项目工程文件
├── SKILL.md                            # 可选：运行时 AI 手册（仅复杂 Copilot），见 acl-plugin-ai-copilot
├── Manifest.cs                         # 程序集特性 Manifest 声明
├── {ModuleName}AppResources.cs          # 菜单与页面资源提供者 (IAppResourceProvider)
├── {ModuleName}Module.cs               # 模块启动与服务注册入口 (继承 ModuleStartup)
├── Pages/{EntityName}PageView.cs       # PageView<T> / PageViewConfig<T> UI 与业务钩子
├── Commands/                           # ICommandHandler 后端命令处理器
├── Controllers/                        # 自定义 API 端点（ApiEndpoint 子类）
├── Services/                           # 业务服务接口与实现
├── Models/                             # 插件内部专用 DTO / ViewModel / 对话框模型
└── wwwroot/                            # 静态资源与自定义前端脚本
```

---

## 2. `.csproj` 工程文件规范

插件必须采用 `Microsoft.NET.Sdk.Razor` SDK，并配置自动拷贝构建目标：

```xml
<Project Sdk="Microsoft.NET.Sdk.Razor">

  <ItemGroup>
    <ProjectReference Include="..\..\Framework\ACLPlugins.Core\ACLPlugins.Core.csproj" />
    <!-- 可选：仅当插件含自定义 .razor 页或使用 AclTable 时引用 -->
    <!-- <ProjectReference Include="..\..\Framework\ACLPlugins.UI.Web\ACLPlugins.UI.Web.csproj" /> -->
    <ProjectReference Include="..\..\Framework\ACLPlugins.Data\ACLPlugins.Data.csproj" />
    <ProjectReference Include="..\..\Framework\ACLPlugins.Abstractions\ACLPlugins.Abstractions.csproj" />
    <!-- 用内容引擎时再加：Framework/ACLPlugins.Content/ACLPlugins.Content.csproj -->
  </ItemGroup>

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>

  <!-- 自动拷贝编译输出与配置文件到 Host plugins 目录 -->
  <Target Name="CopyPlugin" AfterTargets="Build">
    <MakeDir Directories="$(MSBuildThisFileDirectory)..\..\ACLPlugins.Host\plugins\{ModuleName}\wwwroot" />
    <ItemGroup>
      <PluginWwwRoot Include="$(ProjectDir)wwwroot\**\*.*" />
      <PluginConfigs Include="$(ProjectDir)config.json;$(ProjectDir)version.json" Condition="Exists('$(ProjectDir)config.json')" />
    </ItemGroup>
    <Copy SourceFiles="@(PluginWwwRoot)" DestinationFolder="$(MSBuildThisFileDirectory)..\..\ACLPlugins.Host\plugins\{ModuleName}\wwwroot\%(RecursiveDir)" Condition="Exists('$(ProjectDir)wwwroot')" />
    <Copy SourceFiles="@(PluginConfigs)" DestinationFolder="$(MSBuildThisFileDirectory)..\..\ACLPlugins.Host\plugins\{ModuleName}" Condition="Exists('$(ProjectDir)config.json')" />
    <Copy SourceFiles="$(OutputPath)$(AssemblyName).dll" DestinationFolder="$(MSBuildThisFileDirectory)..\..\ACLPlugins.Host\plugins\{ModuleName}" />
  </Target>

  <!-- 共享业务实体引用：绝对禁止 projitems 或 *.cs 通配符，按需逐个文件精准软链接 -->
  <ItemGroup>
    <Compile Include="..\..\ACL.SharedEntities\{Category}\{EntityName}.cs" Link="SharedEntities\{Category}\{EntityName}.cs" />
  </ItemGroup>
</Project>
```

`ACLPlugins.Core` 是普通类库（实体、PageView、规则）。Blazor 组件、FluentUI、框架 `wwwroot` 在 `ACLPlugins.UI.Web`：有自定义 `.razor` 页或要用 `AclTable` / 宿主挂载时必须引用它。库查询与 SqlSugar 适配在 `ACLPlugins.Data`。内容引擎在 `ACLPlugins.Content`，仅用内容类型/内容项时再加。前端脚本地址仍是 `/_content/ACLPlugins.Core/...`（UI.Web 用 `StaticWebAssetBasePath` 保留）。

---

## 3. 模块 Manifest 声明与 ModuleStartup 入口

按 Checklist 拆分为两个独立文件：`Manifest.cs` 声明程序集元数据，`{ModuleName}Module.cs` 继承 `ModuleStartup` 处理依赖注入与初始化。

**`Manifest.cs`**

```csharp
using ACLPlugins.Abstractions;

[assembly: Manifest(
    Id = "{ModuleName}",
    Name = "{模块中文名称}",
    Description = "{模块功能描述}",
    Author = "ACL Team",
    Order = 10
)]
```

**`{ModuleName}Module.cs`**

```csharp
using System;
using Microsoft.Extensions.DependencyInjection;
using ACLPlugins.Abstractions;
using ACLPlugins.Core;
using ACLPlugins.Data;

namespace ACLPlugins.{ModuleName}
{
    public class {ModuleName}Module : ModuleStartup
    {
        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IAppResourceProvider, {ModuleName}AppResources>();
        }

        public override void Configure(IServiceProvider serviceProvider)
        {
            InitTablesIfEnabled(serviceProvider, typeof({EntityName}));
        }
    }
}
```

---

## 4. 菜单与资源声明 (`{ModuleName}AppResources.cs`)

实现 `IAppResourceProvider` 接口，定义模块菜单节点：

```csharp
using System.Collections.Generic;
using ACLPlugins.Core;
using ACLPlugins.Abstractions;
using ACL.SharedEntities;

namespace ACLPlugins.{ModuleName}
{
    public class {ModuleName}AppResources : IAppResourceProvider
    {
        public IEnumerable<AppResource> GetResources()
        {
            return new List<AppResource>
            {
                new AppResource
                {
                    Code = "{EntityName}",
                    Name = "{菜单显示名称}",
                    Category = "{所属业务分类}",
                    // 支持 fluent:box-24-regular (Fluent UI 图标) 或 bi bi-truck (Bootstrap 图标)
                    MenuIcon = "fluent:box-24-regular",
                    // 指定 EntityType 可自动绑定 ModuleCode、ScopeKey 权限以及 /entity/{EntityName} 默认路由
                    EntityType = typeof({EntityName})
                }
            };
        }
    }
}
```

---

## 4.5. 插件运行时配置文件规范 (`config.json` / `version.json`)

- **`config.json`**：插件的独立运行时环境配置文件（等同于插件的 `appsettings.json`），用于配置插件专属业务参数（若插件使用 Host 主程序共享数据库上下文，则无需配置 `ConnectionStrings`）：

```json
{
  "{ModuleName}Settings": {
    "DefaultLevel": 3,
    "EnableCache": true
  }
}
```

- **`version.json`**：插件版本控制文件：

```json
{
  "version": "1.0.0",
  "buildTime": ""
}
```

---

## 5. PageView 统一定义 (`Pages/{EntityName}PageView.cs`)

带业务钩子继承 `PageView<T>`，纯 UI 继承 `PageViewConfig<T>`（详见 `acl-plugin-entity-module` Skill）：

```csharp
using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.{ModuleName}
{
    public class {EntityName}PageView : PageView<{EntityName}>
    {
        protected override void OnGlobal()
        {
            View.DomainName("{业务领域名称}");
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.Code).Header("编码");
            View.BindProperty(p => p.Name).Header("名称");
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.Code).Header("编码").Required();
            View.BindProperty(p => p.Name).Header("名称").Required();
        }
    }
}
```

---

## 6. 解决方案挂载 (`src/ACLPlugins.slnx`)

新建插件项目后，必须将其加入 `src/ACLPlugins.slnx` 的 `/Modules/` 节点下：

```xml
  <Folder Name="/Modules/">
    <Project Path="Modules/ACLPlugins.{ModuleName}/ACLPlugins.{ModuleName}.csproj" />
  </Folder>
```

完成上述配置后，运行 `dotnet build src/ACLPlugins.slnx` 验证无错即可。
