---
name: acl-plugin-distributed
description: ACLPlugins 分布式缓存、分布式锁、事件总线与 Redis 使用规范。当在插件或框架中注入 IDistributedCache、IDistributedLock、IEventPublisher、IEventHandler、IRedisService，或配置 Redis:Configuration、EventBus:Transport、跨节点 DataProtection / Antiforgery 时使用。
---

# ACLPlugins 分布式能力与 Redis 开发规范

插件代码默认按**单机/多实例透明切换**编写：未配置 `Redis:Configuration` 时自动走进程内实现，配置后自动切为 Redis，无需业务代码分支判断。

## 1. 依赖分层（先选抽象，按需下沉）

| 场景 | 依赖项目 | 注入接口 | 未配置 Redis 时的行为 |
| :--- | :--- | :--- | :--- |
| 通用缓存 | `ACLPlugins.Abstractions` | `IDistributedCache` | `MemoryDistributedCache` |
| 互斥防重 / 临界区 | `ACLPlugins.Abstractions` | `IDistributedLock` | `LocalDistributedLock` |
| 跨插件 / 跨节点事件 | `ACLPlugins.Abstractions` | `IEventPublisher` / `IEventHandler<T>` | 进程内派发（`NullEventBusTransport`） |
| 高级 Redis 结构（ZSet / Lua / Bitmap） | `ACLPlugins.Redis.Abstractions` | `IRedisService` | `NullRedisService.Instance`（`Database == null`） |

- 共享连接由宿主 `IRedisService` 统一托管并自动桥接进每个 Shell 代际（`CollectibleAssemblyLoadContext` 已共享 `ACLPlugins.Redis.Abstractions` 与 `StackExchange.Redis`）。复用注入的 `IRedisService`，不要在插件内自行 `ConnectionMultiplexer.Connect`。
- 直接使用 `IRedisService` 时，先判 `redis.Database != null`（或启动注册期判 `services.IsRedisConfigured()`），键名统一带 `redis.InstancePrefix`，并在单机模式下提供降级路径或明确提示。

## 2. 分布式锁（`IDistributedLock`）

- 优先使用 `await using var locker = await distributedLock.AcquireLockAsync(key, expiration, ct);` 或 `TryAcquireLockAsync`。
- **区分竞争与故障**：
  - `TryAcquireLockAsync` 返回 `(null, false)` 表示锁正被他人持有（正常竞争）；
  - Redis 断连或存储异常会抛出 `DistributedLockUnavailableException`（基础设施故障），切勿将其当作“锁被占用”吞掉。
- **`expiration` 语义**：表示进程崩溃/失联后的租约兜底 TTL，不是业务执行上限。`RedisLock` 内置看门狗按 `expiration / 3` 自动续期直至 `DisposeAsync()`；`LocalDistributedLock` 在进程存活期内同样持续持有直至释放。
- **工作流定时与实例推进**：仍遵循 [设计决定 0008](../../../docs/设计决定/0008-workflow-multi-instance-conditional-update.md) 使用数据库条件更新，不改用 Redis 锁。强资金/强库存一致性以数据库唯一约束或乐观锁版本列兜底。

## 3. 事件总线（`IEventPublisher` / `IEventHandler<T>`）

- **Handler 必须幂等**：远端传输（Redis Streams / RabbitMQ）均为 At-Least-Once 竞争消费，一条消息在集群内只投递给一个节点；失败、无活动 Shell 或切代时会向上抛错并触发重试，超过上限转入死信（Redis `:dlq` / RabbitMQ `acl.events.dlq`）。
- **事件类型放置**：跨插件共享事件放 `ACLPlugins.Abstractions`（或其它宿主共享契约程序集）；仅本插件内消费的事件也可定义在插件程序集内（消费端在同一 `ShellLease` 内解析并按代缓存委托）。
- **配置单一事实源**：事件总线传输模式只由 `EventBus:Transport`（`InProcess` | `RabbitMQ` | `Redis`）控制。非预期取值或配置为 `Redis` 却缺失 `Redis:Configuration` 时，宿主启动即抛 `FatalStartupException`。

## 4. 缓存与 DataProtection 边界

- 宿主启用有效 `Redis:Configuration` 后，默认开启 `IDistributedCache`（经非 `IDisposable` 包装器 `RedisCacheWrapper` 保护共享连接不被越权关闭）、`IDistributedLock` 与 `DataProtection` 密钥持久化，并通过 `PostConfigure<DataProtectionOptions>` 基于 `InstancePrefix` 统一跨节点 `ApplicationDiscriminator`（保证不同部署路径下 Antiforgery 令牌可跨节点解密）。
- `PageConfig` 仍为进程内 `IMemoryCache`（30 分钟过期），不受 Redis 配置影响。
