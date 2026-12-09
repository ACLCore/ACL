---
title: 框架简介
description: 元数据出页面、Blazor 外壳、单点声明、分层与请求走向。
outline: [2, 3]
---

# 框架简介

业务按插件交付。`ACLPlugins.Host` 运行期扫描 `plugins`，装成一代 Shell。

## 1. 元数据驱动视图

标准实体页不写 `.vue` / `.jsx` / `.razor`。继承 `PageView<T>`，用 C# 声明查询、列、表单、工具栏。Shell 构建时扫成元数据。

`/view/{ViewCode}` → `EntityPage` 挂 Vue `AclPageRenderer`。查询 / 保存 / 导入导出进 `DataOperations`，与视图共用同一份元数据。

`PageType` 默认 `MetaPage`；盖不住再写 `BlazorPage` / `VuePage` / `ReactPage`。

## 2. 外壳与页面 / 弹窗

登录、侧栏、路由与页面会话由 Blazor 承载。标准用元数据；复杂交互才自定义前端。

| | 元数据（默认） | 自定义 |
|---|---|---|
| **页** | `PageView<T>` → `AclPageRenderer` | `.razor` / `.vue` / `.jsx` |
| **弹窗** | `EditMode.Dialog`、`AsLookup` / `openSelectionDialog` | Blazor `<FluentDialogBody>` + `IDialogService`、Vue `openComponentDialog` |

| 类型 | 路由 |
|---|---|
| `MetaPage` | `/view/{ViewCode}` |
| `VuePage` / `ReactPage` | `/ext/{插件}/{路径}` |
| `BlazorPage` | 与 `@page` 一致 |

命令：`executeCommand` → `ICommandHandler`；Blazor 弹窗走 `HostUI.dispatchCommand`。见[命令与弹窗](./commands)。

## 3. 单点声明

| 关注点 | 声明处 | 运行时 |
|---|---|---|
| **校验** | 实体特性 + `[BusinessRules].OnSavingAsync` | 数据操作 / 聚合保存跑一次；前端不重复写 |
| **跨表列** | `[Ref(nameof(导航), nameof(字段))]` | `RefPropertyDataLoader` 标量子查询 |
| **选择器回显** | `ValueField` / `DisplayField` + `.DisplayFrom` | `AclSelectionInput` / `AclCascader` |
| **标准 CRUD** | `PageView<T>` | `/api/data/{entity}/*` |

## 全景

```mermaid
flowchart TB
  subgraph Client["客户端"]
    Browser["浏览器<br/>侧栏 · 列表 · 草稿"]
  end

  subgraph Process["宿主进程"]
    Host["Host<br/>登录 · Blazor 外壳 · 静态资源"]
    subgraph Gen["当前一代 Shell"]
      Plugin["业务插件<br/>PageView · 菜单 · 命令 · 数据源"]
      Gateway["数据操作<br/>鉴权 · 组织范围 · 校验"]
    end
  end

  subgraph Store["持久化"]
    DB[("数据库")]
  end

  Shared["共享实体<br/>ACL.SharedEntities"]

  Browser --> Host --> Plugin --> Gateway --> DB
  Shared -.-> Plugin
  Shared -.-> Gateway

  classDef client fill:#e7f0f6,stroke:#3d6f91,color:#16324a
  classDef host fill:#f3f1ea,stroke:#8a7a5c,color:#16324a
  classDef shell fill:#eef6ef,stroke:#4f7a58,color:#16324a
  classDef data fill:#f6eee7,stroke:#9a6b45,color:#16324a
  classDef shared fill:#fff,stroke:#8a93a0,stroke-dasharray:4 3,color:#16324a
  class Browser client
  class Host host
  class Plugin,Gateway shell
  class DB data
  class Shared shared
```

## 四条约束

1. **插件是装配单元**：`plugins/{Name}/`；停用不加载；插件间不互相引用程序集。  
2. **表结构只在 `ACL.SharedEntities`**：`partial` + `BaseEntity`；插件用 `<Compile Link>` 显式链接。  
3. **标准读写走数据操作**：自定义命令写库仍用 `IRepository<T>` / `IUnitOfWorkManager` / `DataOperations.SaveAsync`。  
4. **菜单与权限在后端**：`IMenuRegistrar`；`CMD.{模块}.{资源}.{动作}`；保存时服务端再鉴权。

## 分层

| 目录 | 层 |
|---|---|
| `Framework/ACLPlugins.*` | 框架 |
| `ACL.SharedEntities` | 共享实体 |
| `Modules/ACLPlugins.*` | 业务插件 |
| `ACLPlugins.Host` | 宿主 |

```csharp
builder.Services.AddAclRuntime(builder.Configuration);
await app.UseAclRuntimeAsync();
```

新 Shell 建成功才切换；失败则上一代继续跑。

## 请求走向

```text
浏览器
  → GET /api/meta/{ViewCode}/ui
  → /api/data/{Entity}/list|save|export …
  → POST /api/command/execute（或 HostUI.dispatchCommand）
  → Shell 路由（TraceId → 本地化 → Cookie → 分发）
  → DataOperations / CommandDispatcher / ApiEndpoint
     鉴权 → 组织范围 → 业务规则
  → 数据内核 → Seal → ApiResponse / CommandResult
```

接着看[开发流程](./feature)或[运行原理](./runtime)。
