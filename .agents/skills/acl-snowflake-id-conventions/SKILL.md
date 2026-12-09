---
name: acl-snowflake-id-conventions
description: Use when writing or modifying任何涉及实体 ID（雪花ID / Snowflake ID / long 主键）的前端 JS/Vue 代码或后端 C# 序列化代码。Use when编写自定义命令 JS、Lookup 弹窗、表格行选择、ID 传参、或 JSON 序列化配置时必须遵循。
---

# ACLPlugins 雪花 ID 全链路规范

## 核心原则

**ID 是标识符，不是数字。在 JS 中永远当字符串处理，绝不转 Number。**

> 雪花 ID 为 64 位整型（18~19 位），超过 JS `Number.MAX_SAFE_INTEGER`（$2^{53}-1$ = 16 位）。
> 任何 `Number()` / `parseInt()` / `+id` / JSON 裸数字解析都会**不可逆地截断末位**。

---

## 框架已建立的闭环（不需要改，不需要补丁）

```
后端输出          前端保持           前端提交           后端输入
long → "string"   字符串原样透传     JSON.stringify     "string" → long
LongToString      不转 Number       原样发出           AllowReadingFromString
Converter                                              + LongToStringConverter
```

| 层 | 注册点 | 作用 |
|:---|:---|:---|
| API 统一出口 | `PluginRoutingMiddleware._jsonOptions` | 所有 `long` 序列化为 `"string"` |
| MVC Controllers | `AclRuntimeExtensions.AddJsonOptions` | Controller 接口同上 |
| 命令反序列化 | `ViewCommandHandler.JsonOptions` | `"string"` → `long` 无损解析 |
| 数据操作 | `DataOperations.JsonOptions` | `AllowReadingFromString` |

---

## 命令 payload 的两种形状（排查「请选择…」时先看这里）

工具栏没有配 JS 时，`commandRunner.js` 直接发选中行主键的字符串数组：

```json
{ "commandName": "...", "payload": ["893061854811652096"] }
```

`ViewCommandHandler` 对这个数组做两件事：填 `args.SelectedIds`，并尝试反序列化成 `TData`。

| `TData` 声明 | `data` | `args.SelectedIds` | 取 id 的写法 |
|:---|:---|:---|:---|
| `List<long>` | 有值 | 有值 | 直接用 `data` |
| 请求对象（`{NcrId}`、`{OrderId}`） | `null` | 有值 | `data?.XxxId > 0 ? data.XxxId : args.SelectedIds.FirstOrDefault()` |
| 实体数组（`EntityListCommandHandler`） | 有值 | 空 | 用 `data`，这里不是选中行 |

所以请求对象形状的命令必须回落到 `args.SelectedIds`，不要因为 `data` 是 null 就判定「没选行」。

**症状与定位**：页面明明选了一行，命令仍返回「请选择…」。先抓 `/api/command/execute` 的请求体。
payload 里有完整 18 位 ID 就不是精度问题，是这条回落链断了 —— 改基类，不要为这个命令补一个 JS 脚本。

---

## 前端 JS 规范

### ✅ 正确做法

```javascript
// 取 ID —— 原样使用，保持字符串
const id = row.id ?? row.Id;

// 过滤空值 —— 用字符串判断
const ids = rows
    .map(r => r.id ?? r.Id)
    .filter(id => id != null && String(id).trim() !== '')
    .map(id => String(id));

// 发送到后端 —— 字符串数组
await context.executeHandler(ids);
// payload: ["880020339940130816", "880016989496541184"]

// 比较 ID —— 字符串比较
const match = tableData.find(r => String(r.id ?? r.Id) === String(targetId));
```

### ❌ 严禁做法

```javascript
// ❌ Number() 转换 —— 精度丢失！
.map(id => Number(id))        // "880020339940130816" → 880020339940130800

// ❌ parseInt 转换 —— 同样丢失！
.map(id => parseInt(id))      // "880020339940130816" → 880020339940130800

// ❌ 一元加号 —— 隐式 Number
.filter(id => +id > 0)        // 隐式转为浮点数

// ❌ 数值大小比较 —— 隐式转 Number
.filter(id => id > 0)         // 字符串 "880..." 虽然能 > 0，但语义不明确

// ❌ JSON 裸数字（第三方接口场景）
{ "id": 880020339940130816 }   // JSON.parse 直接截断
```

---

## 后端 C# 规范

### 不需要做的事

- ❌ 不需要在业务 Handler 里手动解析 `List<string>` 再 `long.TryParse` —— 基类 `ViewCommandHandler` 已处理
- ❌ 不需要在 Service 层做 `Math.Abs(id1 - id2) < N` 的模糊匹配兜底 —— 根因在前端
- ❌ 不需要在单个端点手动配置 `LongToStringConverter` —— 全局已注册

### 需要确认的事

- ✅ 自定义 `JsonSerializerOptions` 时，记得加 `LongToStringConverter` 和 `NullableLongToStringConverter`
- ✅ 新建 `ApiEndpoint` 走 `PluginRoutingMiddleware` 统一序列化，无需额外处理
- ✅ `ViewCommandHandler<TData, TResult>` 的泛型 `TData` 包含 `long` 时，框架自动从字符串反序列化

---

## 常见错误与修复

| 症状 | 根因 | 修复 |
|:---|:---|:---|
| 选了行仍报「请选择…」 | 请求对象形状的 `TData` 没回落到 `args.SelectedIds` | 见上节，改基类 |
| 后端收到的 ID 末位变成 `00` | 前端 JS 用了 `Number(id)` | 改为 `String(id)` |
| `JSON.parse` 后 ID 已截断 | 第三方 API 返回裸数字 `{"id": 88002...}` | 用 `json-bigint` 库的 `storeAsString` 模式 |
| 修改了 JS 但行为不变 | 浏览器缓存了旧 JS 文件 | `Ctrl+F5` 强制刷新 / 清除缓存 |
| 查询返回空但数据库有记录 | ID 精度丢失导致 `WHERE Id IN (...)` 匹配不上 | 检查前端是否 Number 转换了 ID |

---

## 自查清单（编写自定义命令 JS 前）

- [ ] 代码中是否有 `Number(id)` / `parseInt(id)` / `+id`？→ 全部改为 `String(id)`
- [ ] ID 比较是否用 `===` 字符串比较？→ 两侧都 `String()` 包裹
- [ ] `executeHandler(payload)` 的 payload 是否为字符串数组？→ 确认不是数字数组
- [ ] 是否需要手动配 `LongToStringConverter`？→ 走框架统一出口则不需要
