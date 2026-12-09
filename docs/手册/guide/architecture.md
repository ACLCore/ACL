---
title: 架构
description: 请求分层、Blazor 多前端容器、标准保存时序。
outline: [2, 3]
---

# 架构

## 运行时请求链路

浏览器只和宿主进程说话。宿主把请求交给当前一代 Shell，Shell 再分到业务插件。插件经数据操作访问数据库。视图渲染和数据持久化共用同一套实体定义。

```mermaid
flowchart TB
  subgraph Client["客户端"]
    Browser["浏览器<br/>侧栏 · 视图 · 未保存草稿"]
  end

  subgraph Process["宿主进程 ACLPlugins.Host"]
    Host["登录会话 · Blazor 外壳 · 插件静态资源"]
    subgraph Gen["当前一代 Shell"]
      direction TB
      Plugin["业务插件<br/>PageView · IMenuRegistrar · Command · DataSource"]
      Gateway["数据操作<br/>动作鉴权 · 组织过滤 · 业务规则"]
    end
  end

  subgraph Store["持久化"]
    DB[("业务库 / 系统表 / 节点租约")]
  end

  Shared["共享实体 ACL.SharedEntities<br/>表结构唯一事实源"]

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

| 层次 | 职责边界 |
|---|---|
| **浏览器** | 展示侧栏与业务视图，维护未保存草稿，发起查询、保存与命令请求 |
| **宿主进程** | 承载进程入口、Cookie 认证、Blazor 外壳与插件静态资源映射，不包含具体业务实现 |
| **当前一代 Shell** | 封装当次成功加载的插件程序集、依赖注入容器、视图元数据表与路由表 |
| **业务插件** | 提供本模块的 `PageView`、`IMenuRegistrar`、`ICommandHandler`、`DataSource` 与自定义端点 |
| **数据操作** | 统一承接实体查询、保存、导入与导出，执行动作鉴权、组织过滤与实体业务规则 |
| **共享实体** | 定义物理表映射、落库列、跨表引用属性、本行计算列与校验规则，由各插件按文件链接复用 |
| **数据库** | 存储业务表、系统菜单、RBAC 授权数据及雪花主键节点租约 |

## 多前端容器拓扑

宿主用 Blazor 做统一外壳。同一已认证页面会话里，按资源类型挂三类前端页面：

```mermaid
flowchart TB
  Browser["浏览器"] --> ShellUi["Blazor 外壳<br/>登录 · 侧栏 · 路由"]

  subgraph Pages["同一页面会话内的页面"]
    direction LR
    Meta["元数据页 /view<br/>AclPageRenderer"]
    ExtVue["Vue /ext"]
    ExtReact["React /ext"]
    Razor["Blazor 页"]
  end

  Gateway["数据操作 / 命令网关"]

  ShellUi --> Meta
  ShellUi --> ExtVue
  ShellUi --> ExtReact
  ShellUi --> Razor
  Meta --> Gateway
  ExtVue --> Gateway
  ExtReact --> Gateway
  Razor --> Gateway

  classDef client fill:#e7f0f6,stroke:#3d6f91,color:#16324a
  classDef shell fill:#f3f1ea,stroke:#8a7a5c,color:#16324a
  classDef page fill:#eef6ef,stroke:#4f7a58,color:#16324a
  classDef gw fill:#f6eee7,stroke:#9a6b45,color:#16324a
  class Browser client
  class ShellUi shell
  class Meta,ExtVue,ExtReact,Razor page
  class Gateway gw
```

- **实体元数据页**：绝大多数业务页走这条路。只写 C# `PageView<T>`，公共 Vue 渲染器负责画界面。
- **自定义前端页**：排程画板、流程设计器、权限树这类复杂交互才用。通过 `AppResource.PageType` 显式声明。

## 标准保存时序

```mermaid
sequenceDiagram
  participant Page as 前端草稿
  participant Gw as 数据操作
  participant Perm as 权限与组织校验
  participant Rule as 实体特性与 BusinessRules
  participant DB as 数据库
  Page->>Gw: 提交本批新增、修改、删除
  Gw->>Perm: 按实际动作鉴权并校验当前组织范围
  Perm-->>Gw: 鉴权通过
  Gw->>Rule: 执行字段特性与 OnSavingAsync
  Rule-->>Gw: 校验通过
  Gw->>DB: 在同一保存管道内写入主从数据
  DB-->>Page: 成功则清空草稿，失败则返回错误并保留草稿
```

业务插件之间没有程序集引用，也不能横向直接调用。模块 A 要读或关联模块 B 的主数据时，双方各自链接 `ACL.SharedEntities` 里同一份实体源文件，再经数据操作或仓储抽象访问。
