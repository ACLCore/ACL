---
title: 部署
description: 雪花 WorkerId、页面配置缓存与手册静态站构建。
outline: [2, 3]
---

# 部署

唯一宿主进程是 `ACLPlugins.Host`。业务插件放在宿主的 `plugins/` 目录下。上线前先配好雪花主键节点号，并弄清多实例下的缓存失效策略。

## 1. 雪花主键 `WorkerId` 与租约

系统主键用 64 位雪花算法。其中含 10 位进程节点号（`workerId`，范围 `0..1023`）。连同一数据库的任意两个运行中进程必须用不同的 `WorkerId`，否则可能主键冲突。

### 配置要求

- 生产环境必须用环境变量 `IdGenerator__WorkerId`（或配置键 `IdGenerator:WorkerId`）为每个进程显式指定节点号。
- 多台服务器、单机多实例、滚动发布期间新旧并存的实例，都算独立进程，必须分配不同数值。
- 生产环境下未配置或数值越界时，宿主直接拒绝启动，不会回退到 `0`。
- 不要在提交到版本库的 `appsettings.json` 里固化生产 `WorkerId`。

```bash
IdGenerator__WorkerId=1 dotnet ACLPlugins.Host.dll
```

### 数据库租约保护

宿主启动时会把当前进程的 `WorkerId` 登记到表 `SYS_ID_WORKER_LEASE`，并按数据库服务器时间定期续约：

- **冲突拦截**：用来检测是否有另一个存活进程占用了相同 `WorkerId`。该表只做租约互斥，不负责自动分配节点号。
- **接管策略**：同一主机、同一启动标识且原进程已退出的实例可立即接管租约；跨主机接管必须等原租约过期。
- **失联停发**：运行期间若续约失败超出安全窗口，或检测到租约被其他进程抢占，当前进程会立即停止生成新主键。此时应先查数据库连接与实例节点号配置。

同一套多实例也跑工作流：每台都扫描定时流程，执行权由数据库条件更新决定。会执行流程的节点加载同一套插件。业务事件要跨进程时走共享队列。做法见 [工作流与通知](./workflows) 的「多台宿主」，取舍见设计决定 `0008`。

## 2. 页面配置进程内缓存

页面级个性化配置缓存在各宿主进程本地内存（`IMemoryCache`）里，默认过期 30 分钟。在某一实例上改页面配置后，当前实例立即失效并生效；其余实例最长 30 分钟后自动刷新。要让所有实例立刻同步，可滚动重启其余实例。

## 3. Redis 多实例共享与事件总线（可选）

多台宿主并发服务时，可通过配置 Redis 共享缓存、分布式锁与防伪令牌（Antiforgery / DataProtection）密钥环，取舍见设计决定 `0009`：

- **留空即单机**：`Redis:Configuration` 为空时，宿主自动回退为进程内实现（内存缓存 + `LocalDistributedLock` + 本地密钥环），不依赖外部 Redis。
- **配置即共享**：通过 `Redis__Configuration`（支持单节点、Cluster 逗号多节点及 Sentinel `serviceName=...`）和 `Redis__InstancePrefix`（同集群保持一致）启用后，自动开启共享 `IDistributedCache`、`RedisLock` 以及基于统一 `ApplicationDiscriminator` 的跨节点 DataProtection / Antiforgery 密钥共享。
- **事件总线**：由 `EventBus__Transport`（`InProcess` / `RabbitMQ` / `Redis`）唯一控制。配置为 `Redis` 时走 Redis Streams 消费者组与 `:dlq` 死信流；配置非法或选 `Redis` 却缺失连接串时，宿主启动期直接拒绝启动。

## 4. 构建与发布本手册站点

本手册基于 VitePress，源码在仓库 `docs/手册/`。发布构建时注入公开站点根地址 `DOCS_URL`，用来生成带绝对地址的站点地图与规范链接：

```bash
# 部署在域名根路径
DOCS_URL=https://docs.example.com npm run build

# 部署在子路径（如 /manual/）
DOCS_URL=https://example.com DOCS_BASE=/manual/ npm run build
```

构建产物输出到 `docs/手册/.vitepress/dist/`，包含：

- 各页面独立的 `<title>`、`<meta name="description">` 与 Open Graph 标签；
- `<link rel="canonical">`、`hreflang="zh-CN"` 与 `WebSite` / `TechArticle` JSON-LD 结构化数据；
- `sitemap.xml` 与指向该站点地图的 `robots.txt`；
- 面向 IIS 的 `web.config`（把无扩展名 URL 重写到对应 `.html`；宿主 IIS 需安装 URL Rewrite 模块）。
