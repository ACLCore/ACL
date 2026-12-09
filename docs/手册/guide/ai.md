---
title: AI 能力
description: "[AiTool]、模型配置与插件根目录 SKILL.md；编码期与运行时两套勿混。"
outline: [2, 3]
---

# AI 能力

运行时助手由 `AiAssistant` 插件提供。它走 OpenAI Chat Completions 兼容协议（DeepSeek、Ollama、Kimi 等），并扫描各业务插件的 `[AiTool]`，按当前用户授权范围组装工具集。

业务插件不要直接引用 `AiAssistant` 程序集。仓库里有两套 `SKILL.md`，用途不同：

| 文件位置 | 面向对象 | 用途 |
|---|---|---|
| `.agents/skills/*/SKILL.md` | 编码阶段的 AI Agent | 约束代码生成与架构规范，不进入运行时环境 |
| `Modules/ACLPlugins.{Name}/SKILL.md` | 登录系统后的业务助手 | 构建时复制至 `plugins/{Name}/SKILL.md`，在对话时按工具前缀动态拼入 `system` 提示词 |

## 1. 权限边界

业务助手涉及三类权限码，都要在角色管理里显式授予：

| 场景 | 路由 / 标识 | 权限码 |
|---|---|---|
| 侧栏展示并打开聊天页 | `/ai/chat` | `CMD.AiAssistant.Chat.View` |
| 会话列表、发送消息、切换模型 | `/api/ai/*` | `API.AiAssistant.Chat.View`、`Save`、`SelectProvider` |
| 大模型调用具体业务工具 | `[AiTool("{area}.{action}")]` | 每个工具独立一条 `AI.{模块}.{资源}.{动作}`（由 `PermissionCodes.ForAi` 生成） |

持有页面查看权限（如 `CMD.Library.Book.View`）不会自动拿到对应助手工具权限（`AI.Library.Book.Query`）。用户没有某工具的 `AI.` 权限时，该工具不会下发给模型。助手会说明当前账号无权或系统尚未提供该能力，不会编造业务数据。

## 2. 模型服务商配置

配置写在已部署插件的 `plugins/AiAssistant/config.json`（配置节 `AiAssistantSettings`）。`Kind` 固定为 `openai`。用 `Endpoint`、`ApiKey` 与 `DefaultModel` 区分厂商：

```json
{
  "AiAssistantSettings": {
    "DefaultProvider": "deepseek",
    "AllowUserSelectProvider": true,
    "MaxHistoryMessages": 20,
    "MaxToolResultChars": 4000,
    "MaxToolRounds": 8,
    "SystemPrompt": [
      "你是 ACL 系统内的业务助手。只能使用已提供的 tools 查询或操作数据。",
      "没有对应工具时，说明当前账号无权或系统尚未提供该能力，不要编造业务数据。",
      "回答使用简体中文，简洁准确。"
    ],
    "Providers": [
      {
        "Id": "deepseek",
        "Title": "DeepSeek",
        "Kind": "openai",
        "Endpoint": "https://api.deepseek.com",
        "ApiKey": "",
        "DefaultModel": "deepseek-flash",
        "Models": [
          { "Id": "deepseek-flash", "Title": "Flash" }
        ]
      }
    ]
  }
}
```

## 3. 三层提示词体系

为控制上下文长度并保持模块解耦，运行时提示词分三层：

1. **全局身份层（`AiAssistantSettings.SystemPrompt`）**：只声明助手身份、语言要求与禁止编造数据。不含具体业务模块流程。
2. **单工具描述层（`[AiTool]` 的 `Description`）**：说明单个工具的入参、返回内容及能力边界。单步只读查询（图书检索、物料查询、天气查询）写到这一层就够。
3. **多工具协同层（插件根目录 `SKILL.md`）**：只有插件有多个 `[AiTool]`，且调用顺序或参数约束严格时（例如工作流编排要先列出节点、校验通过后再保存草稿），才在插件根目录写一份 `SKILL.md`。没有多步协同就不要建这个文件。

## 4. 声明 `[AiTool]`

在已有的 `ApiEndpoint` 方法上叠加 `[AiTool("{area}.{action}")]`，就能声明为助手工具。方法必须同时标 `[ApiFunction]`，且开启权限校验（匿名或 `CheckPermission = false` 的方法会被工具扫描器忽略）。

工具名格式是 `{area}.{action}`。`area` 为全小写单词。同一插件内所有工具共用同一个 `area`：

```csharp
[ApiRoute(BasePath = "/api/library/ai", Name = "LibraryAi", Description = "图书助手工具")]
public sealed class LibraryAiEndpoint : ApiEndpoint
{
    [ApiFunction(
        Route = "/books",
        Method = "GET",
        Description = "按索书号或书名查询图书",
        Permission = PermissionCodes.ForAi("Library", "Book", "Query"))]
    [AiTool(
        "library.query",
        Description = "按关键字查询图书（索书号、书名）。不包含馆藏册数与借阅流水。",
        PromptTitle = "查图书")]
    public async Task<ApiResponse<object>> Query(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return Fail<object>("请提供索书号或书名关键字。", KnownErrorCodes.InvalidArgument);

        var key = keyword.Trim();
        var rows = await GetService<IRepository<Book>>()
            .GetListAsync(x => x.Code.Contains(key) || x.Name.Contains(key));
        var items = rows.Take(20).Select(x => new
        {
            id = x.Id.ToString(),
            code = x.Code,
            name = x.Name
        });
        return Ok<object>(new { items });
    }
}
```

- `PromptTitle`：非空时在聊天界面展示为快捷提示词芯片。
- `ConfirmBeforeExecute`：涉及数据写入或状态变更的工具应设为 `true`，执行前由前端弹窗请求用户确认。

## 5. 插件运行时 `SKILL.md` 规范

有多工具协同约束时，在插件工程根目录创建 `SKILL.md`。YAML Frontmatter 里的 `toolPrefix` 必须与该插件 `[AiTool]` 的 `area` 完全一致：

```markdown
---
toolPrefix: library
---

没有出现在本轮 tools 里的接口不要调用。
（此处仅编写模型仅凭工具 Description 容易出错的调用顺序与表达式约束，正文控制在 1000～2000 字以内。）
```

运行时加载规则：

- 只扫描 `plugins/` 一级子目录下的 `SKILL.md`（自动忽略 `.history`、`.temp_`、`.trash`）。
- 仅当本轮对话中用户已获授权的工具名等于 `toolPrefix`，或以 `{toolPrefix}.`、`{toolPrefix}_` 开头时，才把该文件内容拼入本轮 `system` 提示词。
- 单份技能正文上限 8000 字符，单轮注入总上限 24000 字符；文件修改或插件热替换后，下一轮对话自动生效。
