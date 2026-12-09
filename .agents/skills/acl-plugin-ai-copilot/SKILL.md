---
name: acl-plugin-ai-copilot
description: ACLPlugins 运行时 AI 助手的提示词与 [AiTool] 命名约定。当编写 AiTool、助手 SystemPrompt、插件 SKILL.md、工作流 Copilot、或把业务说明写进 AiAssistant config 时必须遵循。
---

# 运行时 AI 助手：工具名与插件 SKILL.md

本仓库有两套「skill」，不要混：

| 给谁 | 放哪 | 用途 |
| :--- | :--- | :--- |
| 写代码的 Agent | `.agents/skills/*/SKILL.md` | 开发规范 |
| 登录后的业务助手 | 插件根目录 `SKILL.md` → 构建拷到 `plugins/{短名}/SKILL.md` | 运行时 system 片段 |

**禁止**把 `.agents` 里的开发规范拷进运行时 `SKILL.md`。

## 三层，越少越好

1. **AiAssistant `config.json` → `AiAssistantSettings.SystemPrompt`**：助手是谁、中文、别编造、天气走 `weather.query`。运维可改。不要在这里写工作流/物料的长流程。
2. **`[AiTool("area.action")]` 的 Description**：单个工具干什么。只读查询通常到此为止（如 `material.query_item`）。
3. **插件根目录一份 `SKILL.md`**：仅当「多个工具怎么配合」靠 Description 会做错时才写。样例：`Modules/ACLPlugins.Workflows/SKILL.md`。没有文件就跳过，**不要每个插件都建一份空话**。

## 权限编码

`[AiTool]` 用 `AI.`（`PermissionCodes.ForAi`）。没贴 `[AiTool]` 的 ApiFunction 用 `API.`（`PermissionCodes.ForApi` / `ForStandaloneApi`）。页面按钮、菜单用 `CMD.`（`PermissionCodes.ForAction`）。

```text
AI.{Module}.{Resource}.{Action}
API.{Module}.{Resource}.{Action}
```

每个 `[AiTool]` 方法单独一条 `AI.`，不要几个工具共用一条码，也不要借页面上的 `CMD.`。设计器的 `Save`、`Manage` 不能代替这些 `AI.`。聊天 HTTP（列会话、发消息、选模型）是 `API.AiAssistant.Chat.View`、`Save`、`SelectProvider`。

## 工具名与 toolPrefix

```text
[AiTool("{area}.{action}")]
```

- `area` 全小写、一个单词，与 `SKILL.md` 头里的 `toolPrefix` **逐字相同**。
- 目录名可以是 `Workflows`，area 仍是 `workflow`（`workflow.list_activities`）。
- 同一插件新工具继续挂同一 `area`，不要第二套前缀。
- 一份 skill 不要写多个 `toolPrefix`。

```markdown
---
toolPrefix: workflow
---

没有出现在本轮 tools 里的接口不要调用。
（其余只写模型会做错的规矩，控制在约 1～2 千字。）
```

漏写或写错 `toolPrefix` 不会报错，只是这份 skill 不会注入。

## 运行时怎么加载

- 扫的是 Host 插件目录下一层的 `SKILL.md`（默认 `ContentRoot/plugins`，可由 `AclRuntime:PluginsPath` / `AclRuntime__PluginsPath` 覆盖；代码用 `PluginPaths`，不要再手写 `Path.Combine(..., "plugins")`）。一级目录，不递归、不读 `.history` / `.temp_` / `.trash`。
- **有本轮已授权工具的 `area.` 前缀才拼进 system**；改文件或热插拔后下一句对话生效。
- `src/Directory.Build.targets` 在插件含 `config.json` 时带 `SKILL.md` 复制步骤，但条件是目标文件已存在（`Exists('$(HostPluginsDir)$(PluginShortName)\SKILL.md')`），不会首次创建；需要构建自动落盘的插件请在自身 `.csproj` 显式拷贝（参考 `ACLPlugins.Workflows.csproj` 的 `CopyPlugin`：`Condition="Exists('$(ProjectDir)SKILL.md')"`）。
- 画板 `definitionId` 等运行时上下文走聊天 hint，不要写进 skill 文件。

## 不要做

- 在 AiAssistant 的 `SystemPrompt` 数组里堆其它插件的业务手册。
- 为物料/天气等单工具查询默认加 `SKILL.md`。
- 把框架开发 skill 当运行时提示词。
