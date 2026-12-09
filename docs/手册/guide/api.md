---
title: API
description: /api/data、/api/command、插件 ApiEndpoint 与统一响应格式。
outline: [2, 3]
---

# API

HTTP 接口分两类：框架内置入口（数据操作、命令网关），以及插件自定义的 `ApiEndpoint`。

标准实体的查询、主从保存、导入导出，全走数据操作。不用给实体写 CRUD Controller。工具栏按钮动作走命令网关。只有对外提供独立业务查询、或对接异构系统时，才在插件里声明 `ApiEndpoint`。

## 1. 框架内置入口

### 数据操作（`/api/data`）

已注册实体的标准操作都进 `DataEndpoint`。路径里的 `{entity}` 是实体类名（如 `Book`）：

| 操作 | HTTP 方法与路径 | 权限校验规则 |
|---|---|---|
| 分页查询 | `GET` / `POST /api/data/{entity}/list` | 校验 `CMD.{模块}.{实体}.View`，并对关联带出属性做查看权限裁剪 |
| 单条或主从保存 | `POST /api/data/{entity}/save` | 按负载实际动作校验 `Add`、`Save`（修改）或 `Delete` 权限 |
| 批量保存与执行 | `POST /api/data/{entity}/execute` | 按批次内实际包含的新增、修改、删除分别校验对应 `CMD.` 权限 |
| Excel 导出与导入 | `/api/data/{entity}/export`、`import-template`、`import-preview`、`import` | 分别校验 `Export` 与 `Import` 权限 |

数据操作还会强制套用当前登录会话的组织范围，并执行实体上的字段特性与 `[BusinessRules]`。

### 命令网关（`/api/command`）

页面工具栏上的自定义命令统一打 `POST /api/command/execute`。`ICommandDispatcher` 路由到对应的 `ICommandHandler`，并校验命令权限。页面按钮不必单独声明 `ApiEndpoint`。

## 2. 插件自定义 `ApiEndpoint`

需要数据操作之外的独立 HTTP 接口时，在插件 `Controllers/` 下写继承 `ApiEndpoint` 的类，用 `[ApiRoute]` 与 `[ApiFunction]` 声明路由。宿主构建 Shell 时自动扫描并映射路由表。

下面这个例子给「图书馆」插件提供按索书号查单本图书的只读接口：

```csharp
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Data;
using ACLPlugins.Security;

namespace ACLPlugins.Library.Controllers;

[ApiRoute(BasePath = "/api/library/books", Name = "LibraryBooks", Description = "图书检索接口")]
public sealed class BookQueryEndpoint : ApiEndpoint
{
    [ApiFunction(
        Route = "/by-code",
        Method = "GET",
        Description = "按索书号查询单本图书",
        Permission = PermissionCodes.ForApi("Library", "Book", "Query"))]
    public async Task<ApiResponse<object>> GetByCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return Fail<object>("请提供索书号。", KnownErrorCodes.InvalidArgument);

        var row = await GetService<IRepository<Book>>()
            .FirstOrDefaultAsync(x => x.Code == code.Trim());
        if (row == null)
            return Fail<object>("未找到对应图书。", KnownErrorCodes.NotFound);

        return Ok<object>(new
        {
            id = row.Id.ToString(),
            code = row.Code,
            name = row.Name
        });
    }
}
```

### 权限编码约定

- **默认生成**：没显式写 `Permission` 时，框架按 `PermissionCodes.ForStandaloneApi` 自动生成 `API.{模块}.{端点名}.{方法名}`。
- **显式对齐资源**：推荐用 `PermissionCodes.ForApi("Library", "Book", "Query")` 生成 `API.Library.Book.Query`。它与页面查看权限 `CMD.Library.Book.View` 相互独立，要在角色管理里单独授。
- **认证控制**：`AllowAnonymous = true` 允许匿名访问；`CheckPermission = false` 只要求已登录、不校验权限码。这两类方法即使标了 `[AiTool]`，也不会进业务助手的工具目录。

## 3. 统一响应格式

`ApiEndpoint` 方法统一返回 `ApiResponse` 或 `ApiResponse<T>`（用基类的 `Ok(...)` 与 `Fail(...)` 构造）：

- **成功响应**：`{ "isSuccess": true, "data": { ... } }`
- **失败响应**：`{ "isSuccess": false, "error": { "code": "...", "message": "...", "traceId": "..." } }`

所有 64 位雪花主键在 JSON 里都序列化成字符串，避免前端 JavaScript 丢精度。若要把同一方法暴露给业务助手做函数调用，在方法上再叠 `[AiTool]`，权限改成 `PermissionCodes.ForAi`，详见 [AI 能力](./ai)。
