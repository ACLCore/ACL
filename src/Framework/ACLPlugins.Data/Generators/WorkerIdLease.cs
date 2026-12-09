using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace ACLPlugins.Data
{
    /// <summary>雪花 workerId 租约行：同一个库里同时活着的进程不能持有同一个 workerId。</summary>
    [Table("SYS_ID_WORKER_LEASE")]
    [SugarTable("SYS_ID_WORKER_LEASE")]
    public class SysIdWorkerLease
    {
        [Key]
        [SugarColumn(IsPrimaryKey = true)]
        public long WorkerId { get; set; }

        [Required]
        [MaxLength(64)]
        [SugarColumn(Length = 64)]
        public string InstanceId { get; set; } = string.Empty;

        [Required]
        [MaxLength(128)]
        [SugarColumn(Length = 128)]
        public string Host { get; set; } = string.Empty;

        /// <summary>持有方进程号；同机重启时用它判断旧进程是否已死，避免等满 TTL。</summary>
        public int ProcessId { get; set; }

        /// <summary>
        /// PID 命名空间身份（Linux <c>/proc/self/ns/pid</c> 的 link target，如 <c>pid:[4026531836]</c>）。
        /// 同主机名但不同容器/命名空间时 PID 不可比；缺失则只靠 TTL，不走 PID 抢占。
        /// </summary>
        [MaxLength(64)]
        [SugarColumn(Length = 64, IsNullable = true)]
        public string? ProcessNamespace { get; set; }

        /// <summary>
        /// 内核启动身份（Linux <c>/proc/sys/kernel/random/boot_id</c>）。
        /// 命名空间 inode 号在不同机器上可能撞车；同主机名 + 同 ns 仍不足以证明「本机上次启动的进程」。
        /// 与 Host / ProcessNamespace 一起匹配后，才允许按 PID 生死做立即接管。
        /// </summary>
        [MaxLength(64)]
        [SugarColumn(Length = 64, IsNullable = true)]
        public string? BootId { get; set; }

        /// <summary>进程启动时间用于识别 PID 被复用；无法读取时保持保守判断。</summary>
        [SugarColumn(IsNullable = true)]
        public long? ProcessStartUtcTicks { get; set; }

        [Required]
        public DateTime HeartbeatAt { get; set; }
    }

    /// <summary>workerId 的使用许可：雪花生成器每发一个 Id 前都要确认本进程仍持有这个号。</summary>
    public interface IWorkerIdGuard
    {
        /// <summary>仍持有时直接返回；租约已丢或续约失败超过安全期时抛异常（信息含 workerId），不发 Id。</summary>
        void EnsureHeld();
    }

    /// <summary>
    /// 基于数据库时间（<c>GetDate()</c>）维护本进程 <c>IdGenerator:WorkerId</c>（0..1023）的租约与后台续约，防止同库冲突。
    /// 租约过期或同机原进程已退出时可接管；丢失或续约超时后拒绝发 Id，待后台重新登记成功后恢复。
    /// </summary>
    public sealed class WorkerIdLease : IWorkerIdGuard, IDisposable
    {
        public const string ConfigKey = "IdGenerator:WorkerId";
        public const long MaxWorkerId = 1023;
        public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(2);
        internal static readonly TimeSpan Renew = TimeSpan.FromSeconds(30);

        /// <summary>
        /// 启动时遇到“疑似废弃”租约时最多等待多久再重试接管。
        /// 确认为活着的持有方（近期心跳或同身份 PID 仍在）时不会等待，立刻失败。
        /// 测试可设为 <see cref="TimeSpan.Zero"/> 以保持快速失败。
        /// </summary>
        public static TimeSpan AcquireWait { get; set; } = Ttl;

        /// <summary>启动等待接管时的重试间隔。</summary>
        public static TimeSpan AcquireRetryInterval { get; set; } = TimeSpan.FromMilliseconds(500);

        /// <summary>
        /// 租约时间源：默认取数据库服务器时间（<c>GetDate()</c>），所有进程用同一个钟。
        /// 测试可替换它来模拟时钟偏差；替换后影响本进程所有租约。
        /// </summary>
        public static Func<ISqlSugarClient, DateTime> DbTimeProvider { get; set; } = db => db.GetDate();

        /// <summary>
        /// 判断本机某 PID 是否仍存活。默认查操作系统进程表；测试可替换。
        /// 查不清时返回 true（保守：不当作孤儿，继续走 TTL），避免误抢仍可能活着的实例。
        /// </summary>
        public static Func<int, bool> ProcessAliveProvider { get; set; } = DefaultProcessAlive;

        /// <summary>当前进程的 PID 命名空间身份；测试可替换。读不到时返回 null（禁用 PID 抢占）。</summary>
        public static Func<string?> ProcessNamespaceProvider { get; set; } = ReadCurrentProcessNamespace;

        /// <summary>当前内核 BootId；测试可替换。读不到时返回 null（禁用 PID 抢占）。</summary>
        public static Func<string?> BootIdProvider { get; set; } = ReadCurrentBootId;

        public static Func<int, long?> ProcessStartProvider { get; set; } = ReadProcessStart;

        private readonly ISqlSugarClient _db;
        private readonly ILogger? _logger;
        private readonly Timer _timer;
        private readonly object _gate = new();
        private int _disposed;
        private long _heldUntilTicks; // Stopwatch 刻度；0 表示未持有
        private bool _lost;

        public long WorkerId { get; }
        public string InstanceId { get; } = Guid.NewGuid().ToString("N");
        public int ProcessId { get; } = Environment.ProcessId;
        public long? ProcessStartUtcTicks { get; } = ProcessStartProvider(Environment.ProcessId);
        public string? ProcessNamespace { get; } = ProcessNamespaceProvider();
        public string? BootId { get; } = BootIdProvider();

        private WorkerIdLease(ISqlSugarClient db, long workerId, ILogger? logger)
        {
            _db = db;
            _logger = logger;
            WorkerId = workerId;
            _timer = new Timer(_ => Heartbeat(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        /// <summary>解析配置值：缺失或不是 0..1023 的整数时抛异常（信息含 workerId）。</summary>
        public static long ParseConfigured(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                throw new InvalidOperationException(
                    $"[IdGenerator] 未配置 {ConfigKey}：多进程部署每个进程必须配置唯一的 workerId（0..{MaxWorkerId}），不会默认用 0。");
            if (!long.TryParse(raw.Trim(), out var id) || id < 0 || id > MaxWorkerId)
                throw new InvalidOperationException(
                    $"[IdGenerator] {ConfigKey}={raw} 无效：workerId 必须是 0..{MaxWorkerId} 的整数。");
            return id;
        }

        /// <summary>在共享库里登记 workerId；同 <see cref="Acquire(ISqlSugarClient, long, ILogger?)"/>，不写 logger。</summary>
        public static WorkerIdLease Acquire(ISqlSugarClient db, long workerId) => Acquire(db, workerId, null);

        /// <summary>
        /// 在共享库里登记 workerId。
        /// 已被确认活着的实例持有时立刻抛异常；持有方已死（同机同身份 PID 消失）或租约过期则接管；
        /// 仅心跳陈旧、尚不能判断时在 <see cref="AcquireWait"/> 内重试。
        /// 续约、释放失败写到 <paramref name="logger"/>（为 null 时写 Serilog）。
        /// </summary>
        public static WorkerIdLease Acquire(ISqlSugarClient db, long workerId, ILogger? logger)
        {
            EnsureSchema(db);
            var lease = new WorkerIdLease(db, workerId, logger);
            var deadline = Stopwatch.GetTimestamp()
                + (long)(Math.Max(0, AcquireWait.TotalSeconds) * Stopwatch.Frequency);
            var waitZero = AcquireWait <= TimeSpan.Zero;

            while (true)
            {
                bool acquired;
                string? acquireDetail = null;
                try { acquired = lease.TryAcquire(out acquireDetail); }
                catch { lease.Dispose(release: false); throw; }

                if (acquired)
                {
                    lease._timer.Change(Renew, Renew);
                    return lease;
                }

                var holder = db.Queryable<SysIdWorkerLease>().Where(l => l.WorkerId == workerId).ToList().FirstOrDefault();
                var now = DbTimeProvider(db);
                var timedOut = waitZero || Stopwatch.GetTimestamp() >= deadline;

                if (holder == null)
                {
                    if (timedOut)
                    {
                        lease.Dispose(release: false);
                        throw new InvalidOperationException(
                            $"[IdGenerator] workerId {workerId} 租约登记失败且库中无持有者行（{acquireDetail ?? "unknown"}）。");
                    }
                }
                else if (IsClearlyLive(holder, now) || timedOut)
                {
                    // 另一个进程明确还活着，或等待耗尽：配置冲突 / 无法接管
                    lease.Dispose(release: false);
                    throw Conflict(workerId, holder, IsClearlyLive(holder, now));
                }

                var sleep = AcquireRetryInterval <= TimeSpan.Zero
                    ? TimeSpan.FromMilliseconds(100)
                    : AcquireRetryInterval;
                Thread.Sleep(sleep);
            }
        }

        private static InvalidOperationException Conflict(long workerId, SysIdWorkerLease holder, bool live)
            => new(
                $"[IdGenerator] workerId {workerId} {(live ? "已被其他实例占用（检测到进程或近期心跳）" : "租约尚未成功接管，无法确认持有进程状态")}（{holder.Host}/pid={holder.ProcessId}/{holder.InstanceId}，心跳 {holder.HeartbeatAt:O}）。"
                + $"请为每个进程配置不同的 {ConfigKey}。");

        /// <summary>
        /// 近期有心跳，或同身份 PID 仍在 → 视为明确存活。
        /// 同机同 BootId/命名空间且 PID 已不存在则绝不是存活（即使心跳时间戳还很新，也是崩溃残留）。
        /// 心跳年龄用 2×续约周期做宽限，避免偶发续约延迟被误判为死亡。
        /// </summary>
        internal static bool IsClearlyLive(SysIdWorkerLease holder, DateTime dbNow)
        {
            if (IsOrphanedLease(holder))
                return false;
            if (holder.HeartbeatAt > dbNow - Renew - Renew)
                return true;
            return IsSameIdentityProcessAlive(holder) == true;
        }

        /// <summary>
        /// 同 Host + BootId + PID 命名空间且记录了 PID：true=仍活着；false=已死；null=无法用 PID 判断。
        /// </summary>
        private static bool? IsSameIdentityProcessAlive(SysIdWorkerLease holder)
        {
            if (holder.ProcessId <= 0) return null;
            if (!string.Equals(holder.Host, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                return null;

            var myBoot = BootIdProvider();
            if (string.IsNullOrEmpty(myBoot) || string.IsNullOrEmpty(holder.BootId))
                return null;
            if (!string.Equals(myBoot, holder.BootId, StringComparison.OrdinalIgnoreCase))
                return null;

            var mine = ProcessNamespaceProvider();
            if (string.IsNullOrEmpty(mine) || string.IsNullOrEmpty(holder.ProcessNamespace))
                return null;
            if (!string.Equals(mine, holder.ProcessNamespace, StringComparison.Ordinal))
                return null;

            if (!ProcessAliveProvider(holder.ProcessId)) return false;
            if (holder.ProcessStartUtcTicks is long expected && ProcessStartProvider(holder.ProcessId) is long actual)
                return expected == actual;
            return true;
        }

        /// <summary>初始化租约表。没有的表新建，已有表补缺的列。</summary>
        public static void EnsureSchema(ISqlSugarClient db)
            => new SqlSugarDbContext(db).InitTables(typeof(SysIdWorkerLease));

        /// <summary>行不存在、已过期、或同机旧进程已死时登记为本实例；成功后刷新持有期。</summary>
        private bool TryAcquire() => TryAcquire(out _);

        /// <summary>行不存在、已过期、或同机旧进程已死时登记为本实例；成功后刷新持有期。</summary>
        private bool TryAcquire(out string? detail)
        {
            detail = null;
            var started = Stopwatch.GetTimestamp();
            var now = DbTimeProvider(_db);
            var existing = _db.Queryable<SysIdWorkerLease>().Where(l => l.WorkerId == WorkerId).ToList().FirstOrDefault();
            bool acquired;
            if (existing == null)
            {
                var row = new SysIdWorkerLease
                {
                    WorkerId = WorkerId,
                    InstanceId = InstanceId,
                    Host = Environment.MachineName,
                    ProcessId = ProcessId,
                    ProcessStartUtcTicks = ProcessStartUtcTicks,
                    ProcessNamespace = ProcessNamespace,
                    BootId = BootId,
                    HeartbeatAt = now
                };
                try
                {
                    var n = _db.Insertable(row).ExecuteCommand();
                    acquired = n == 1;
                    if (!acquired) detail = $"insert returned {n}";
                }
                catch (Exception ex) when (IsUniqueConstraintViolation(ex))
                {
                    // 并发插入主键冲突视为被占用；其它错误原样上抛（不拼原文、不误报「已被持有」）
                    acquired = false;
                    detail = "insert unique conflict";
                }
            }
            else if (existing.InstanceId == InstanceId)
            {
                acquired = RenewRow(now);
                if (!acquired) detail = "renew self failed";
            }
            else if (existing.HeartbeatAt < now - Ttl || IsOrphanedLease(existing))
            {
                // 过期或同机死进程：带旧实例和旧心跳做乐观更新，并发接管只有一个成功
                acquired = _db.Updateable<SysIdWorkerLease>()
                    .SetColumns(l => new SysIdWorkerLease
                    {
                        InstanceId = InstanceId,
                        Host = Environment.MachineName,
                        ProcessId = ProcessId,
                    ProcessStartUtcTicks = ProcessStartUtcTicks,
                        ProcessNamespace = ProcessNamespace,
                        BootId = BootId,
                        HeartbeatAt = now
                    })
                    .Where(l => l.WorkerId == WorkerId && l.InstanceId == existing.InstanceId && l.HeartbeatAt == existing.HeartbeatAt)
                    .ExecuteCommand() == 1;
                if (!acquired) detail = "orphan/expired takeover lost race";
            }
            else
            {
                acquired = false;
                detail = "held by live instance";
            }

            if (acquired) MarkHeld(started);
            return acquired;
        }

        // "2627"/"2601"：SQL Server 唯一键/唯一索引冲突
        private static readonly string[] UniqueViolationMarkers = { "UNIQUE", "PRIMARY KEY", "2627", "2601" };

        private static bool IsUniqueConstraintViolation(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException!)
            {
                foreach (var marker in UniqueViolationMarkers)
                    if (e.Message.Contains(marker, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>
        /// 同机、同 BootId、同 PID 命名空间、且记录的 PID 已不在 → 视为孤儿（kill / 崩溃未走 Dispose）。
        /// 跨机、BootId/命名空间无法确认或不相等、或 PID 未知时不靠这个判断，仍走 TTL。
        /// </summary>
        internal static bool IsOrphanedLease(SysIdWorkerLease existing)
            => IsSameIdentityProcessAlive(existing) == false;

        private static long? ReadProcessStart(int pid)
        {
            try { using var process = Process.GetProcessById(pid); return process.StartTime.ToUniversalTime().Ticks; }
            catch { return null; }
        }

        private static bool DefaultProcessAlive(int processId)
        {
            if (processId <= 0) return false;
            try
            {
                using var process = Process.GetProcessById(processId);
                return !process.HasExited;
            }
            catch (ArgumentException)
            {
                return false; // 无此进程
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch
            {
                return true; // 查不清：保守当作仍存活，交给 TTL
            }
        }

        /// <summary>Linux 使用 PID 命名空间；Windows 使用会话身份。无法读取时返回 null。</summary>
        internal static string? ReadCurrentProcessNamespace()
        {
            try
            {
                if (OperatingSystem.IsWindows()) return WindowsWorkerIdentity.ProcessNamespace;
                if (!OperatingSystem.IsLinux()) return null;
                const string path = "/proc/self/ns/pid";
                if (!File.Exists(path)) return null;
                var target = new FileInfo(path).LinkTarget;
                return string.IsNullOrWhiteSpace(target) ? null : target.Trim();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Linux 读取 boot_id；Windows 查询内核启动 GUID。无法读取时返回 null。</summary>
        internal static string? ReadCurrentBootId()
        {
            try
            {
                if (OperatingSystem.IsWindows()) return WindowsWorkerIdentity.BootId;
                if (!OperatingSystem.IsLinux()) return null;
                const string path = "/proc/sys/kernel/random/boot_id";
                if (!File.Exists(path)) return null;
                var text = File.ReadAllText(path).Trim();
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
            catch
            {
                return null;
            }
        }

        private bool RenewRow(DateTime dbNow)
            => _db.Updateable<SysIdWorkerLease>()
                .SetColumns(l => new SysIdWorkerLease
                {
                    HeartbeatAt = dbNow,
                    ProcessId = ProcessId,
                    ProcessStartUtcTicks = ProcessStartUtcTicks,
                    ProcessNamespace = ProcessNamespace,
                    BootId = BootId,
                    Host = Environment.MachineName
                })
                .Where(l => l.WorkerId == WorkerId && l.InstanceId == InstanceId)
                .ExecuteCommand() == 1;

        private void MarkHeld(long startedTimestamp)
        {
            // 从发起这次续约的时刻起算：数据库里的心跳不早于这一刻，别人最早在心跳 + Ttl 后才能接管
            var until = startedTimestamp + (long)((Ttl - Renew).TotalSeconds * Stopwatch.Frequency);
            lock (_gate)
            {
                _lost = false;
                Volatile.Write(ref _heldUntilTicks, until);
            }
        }

        private void MarkLost()
        {
            lock (_gate)
            {
                _lost = true;
                Volatile.Write(ref _heldUntilTicks, 0);
            }
        }

        public void EnsureHeld()
        {
            if (Volatile.Read(ref _disposed) != 0)
                throw new InvalidOperationException($"[IdGenerator] workerId {WorkerId} 的租约已释放，不能再生成 Id。");
            var until = Volatile.Read(ref _heldUntilTicks);
            if (until == 0 || Stopwatch.GetTimestamp() >= until)
                throw new InvalidOperationException(
                    $"[IdGenerator] 本进程已不再持有 workerId {WorkerId} 的租约（{(_lost ? "已被其他实例接管" : "续约失败超过安全期")}），"
                    + "停止生成 Id 直到重新登记成功，避免与其他实例重复。");
        }

        private void Heartbeat()
        {
            lock (_gate) HeartbeatCore();
        }

        private void HeartbeatCore()
        {
            if (Volatile.Read(ref _disposed) != 0) return;
            try
            {
                if (_lost || Volatile.Read(ref _heldUntilTicks) == 0)
                {
                    TryAcquire(); // 丢失后：行不存在、已过期或同机孤儿才能拿回
                    return;
                }
                var started = Stopwatch.GetTimestamp();
                if (RenewRow(DbTimeProvider(_db))) MarkHeld(started);
                else
                {
                    // 行已不属于本实例（被接管或被删）：立即停发。本轮不重新登记，下一次心跳再试，
                    // 这样丢失总能被观察到，也给接管方留出一个续约周期。
                    MarkLost();
                }
            }
            catch (Exception ex)
            {
                // 续约出错：不延长持有期，到期后 EnsureHeld 自动拒绝发 Id；下次再试。但必须留下痕迹
                Warn(ex, "[IdGenerator] workerId {WorkerId} 续约失败，持有期不延长；到期后停发 Id，下次心跳重试");
            }
        }

        public void Dispose() => Dispose(release: true);

        private void Dispose(bool release)
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _timer.Dispose();
            lock (_gate)
            {
                Volatile.Write(ref _heldUntilTicks, 0);
                if (!release) return;
                try { _db.Deleteable<SysIdWorkerLease>().Where(l => l.WorkerId == WorkerId && l.InstanceId == InstanceId).ExecuteCommand(); }
                catch (Exception ex)
                {
                    Warn(ex, "[IdGenerator] workerId {WorkerId} 释放租约失败，将等租约过期后由其他实例接管");
                }
            }
        }

        private void Warn(Exception ex, string template)
        {
            if (_logger != null) _logger.LogWarning(ex, template, WorkerId);
            else Serilog.Log.Warning(ex, template, WorkerId);
        }
    }
}
