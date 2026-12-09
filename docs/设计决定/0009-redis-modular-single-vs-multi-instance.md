# 0009：Redis 模块化分层与单机/多实例透明切换

## 状态

已采纳（2026-11-27）。已在 `ACLPlugins.Abstractions`、`ACLPlugins.Redis.Abstractions`、`ACLPlugins.Redis`、`ACLPlugins.Runtime` 与 `ACLPlugins.Host` 落地，并附带单元与真实 Redis 集成测试。

## 决定

沿用 ACL 单层插件架构，按 `Abstractions + Implementation` 引入可选的 Redis 基础设施模块，不引入细粒度的 `[Feature]` 开关体系，也不引入 `MultiInstance` 或各子能力的 `Enabled` 开关：

- **配置即切换，配错即拦截**：
  - `Redis:Configuration` 留空 → 注册 `NullRedisService`，缓存、锁、DataProtection 全部走进程内默认实现，单机与本地开发零依赖。
  - `Redis:Configuration` 非空且合法 → 统一启用 Redis 共享 `IDistributedCache`、`IDistributedLock`（`RedisLock`）与 `DataProtection` 密钥持久化（并通过 `PostConfigure<DataProtectionOptions>` 基于 `InstancePrefix` 统一跨节点 `ApplicationDiscriminator`，避免部署路径不同导致 Antiforgery 解密报 400）。
  - `Redis:Configuration` 非空但非法 → 启动期抛 `FatalStartupException`，拒绝静默退化为单机。
- **事件总线单一事实源**：仅由 `EventBus:Transport`（`InProcess` | `RabbitMQ` | `Redis`）决定传输实现，移除 `AclRuntimeOptions.EventBusTransport`。非法取值或 `Redis` 缺配置均启动快速失败；只有显式指定 `Redis` 时才替换传输层，不隐式覆盖 `InProcess` 或 `RabbitMQ`。
- **单连接复用与所有权隔离**：缓存、锁、DataProtection 与事件总线共用同一 `IConnectionMultiplexer`（强制 `AbortOnConnectFail = false` 后台自动重连），连接释放权唯一归属 `IRedisService`；`IDistributedCache` 经不实现 `IDisposable` 的 `RedisCacheWrapper` 包装，防止容器销毁时微软 `RedisCache.Dispose()` 越权关闭共享连接。
- **锁契约语义一致**：
  - 竞争失败返回 `(null, false)`，Redis 不可用或存储故障抛出 `DistributedLockUnavailableException`，二者不混用。
  - `expiration` 表示进程崩溃后的租约兜底 TTL：`RedisLock` 通过看门狗（`expiration / 3`）在持有期自动续期直至 `DisposeAsync()`；`LocalDistributedLock` 在进程存活期同样持续持有直至释放（按 key 引用计数自动回收 `SemaphoreSlim`）。
- **事件可靠性与热重载代际隔离**：
  - Redis 事件总线采用 **Streams + 消费者组 + 跨节点 PEL `DeliveryCount` + `XAUTOCLAIM` + `:dlq` 死信流**（按当前 `_consumerName` 校验 PEL 归属，防止慢节点误杀他节点接管中的消息）；RabbitMQ 补齐退避重投与 `acl.events.dlq` 死信队列。
  - `EventBusConsumerService` 在单次 `ShellLease` 内完成类型解析、反序列化与严格派发，分发委托经 `ConditionalWeakTable<ShellContext, ...>` 按代缓存，避免切代竞态丢事件与旧 ALC 泄漏。
  - 远端发布失败时，`HybridEventPublisher` 记录错误并回退进程内派发（调用方主动取消除外）。
- **依赖边界与插件共享**：普通业务插件仅依赖零第三方依赖的 `ACLPlugins.Abstractions`；需要 Redis 原生结构（ZSet/Lua/Bitmap）的高阶模块引用 `ACLPlugins.Redis.Abstractions` 使用 `IRedisService`（直接暴露 `StackExchange.Redis` 类型以避免薄壳封装）。`CollectibleAssemblyLoadContext` 共享 `ACLPlugins.Redis.Abstractions` 与 `StackExchange.Redis`，`ShellServiceRegistration` 将宿主 `IDistributedCache`、`IDistributedLock`、`IRedisService`、`IDataProtectionProvider` 桥接进每代 Shell。

## 考虑过但没选

- **细粒度 `[Feature]` 与子能力开关（`Cache:Enabled` / `Lock:Enabled`）**：ACL 只有单层插件模型，增加细粒度子开关会制造半分布式的错配状态（例如开了共享缓存却忘了开 DataProtection 导致 Antiforgery 400）。
- **Redis Pub/Sub 做事件总线**：Pub/Sub 是广播且无持久化/ACK，与 RabbitMQ 竞争消费语义矛盾，且节点重启即丢消息；改用 Redis Streams 消费者组对齐 RabbitMQ 语义。
- **SignalR Redis Backplane**：宿主没有自定义 SignalR Hub（Blazor Server 依赖会话粘滞），且对应包存在高危传递依赖漏洞，直接移除不引入。
- **把 `LocalDistributedLock` 做成定时强拆锁**：单机进程崩溃时 OS 已回收信号量，运行中按 `expiration` 强拆反而会破坏仍在执行的临界区，与 `RedisLock` 看门狗语义冲突。
- **用 Redis 锁替代工作流定时与实例推进**：仍维持 [设计决定 0008](./0008-workflow-multi-instance-conditional-update.md) 的数据库条件更新方案，不在工作流引擎上叠第二套协调机制。

## 后果

- 事件消费者遵循 At-Least-Once 语义（包括远端写超时触发本机降级或崩溃重投），业务 `IEventHandler<T>` 必须保持幂等。
- `RedisLock` 属于单主锁 + 看门狗，适用于常规业务防重与并发控制；强资金/强库存扣减仍需数据库唯一约束或乐观锁版本列兜底。
- 生产环境如启用 Redis 共享 DataProtection 且网络非完全隔离，需额外叠加 Redis TLS / ACL 与密钥落盘加密（如证书或 KMS）。
