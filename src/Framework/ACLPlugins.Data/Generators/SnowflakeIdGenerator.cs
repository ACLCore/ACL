using System;

namespace ACLPlugins.Data
{
    /// <summary>
    /// Snowflake 整型 ID 生成器（64 位 long）。客户端生成、基本按时间有序、全局唯一、无需数据库协调。
    /// 位结构：41 位毫秒时间戳 + 10 位工作节点 + 12 位毫秒序列。
    /// 适用：统一后的实体 long 主键，支持批量父子聚合"先装配、一次提交"。
    /// </summary>
    public class SnowflakeIdGenerator : IIdGenerator
    {
        private const long Epoch = 1577836800000L; // 2020-01-01T00:00:00Z (毫秒)
        private const int WorkerIdBits = 10;
        private const int SequenceBits = 12;
        private const long MaxWorkerId = (1L << WorkerIdBits) - 1;   // 1023
        private const long SequenceMask = (1L << SequenceBits) - 1;  // 4095

        private readonly long _workerId;
        private readonly WorkerClock _clock;
        private readonly IWorkerIdGuard? _guard;

        /// <summary>
        /// 同一进程里同一 workerId 的所有实例共用一份时间戳/序列。否则两个实例（DI 单例和
        /// EntityRuntime.IdGenerator，或每次建宿主都 new 一个）在同一毫秒都从序列 0 开始，生成相同的 Id。
        /// </summary>
        private sealed class WorkerClock
        {
            public long LastTimestamp = -1L;
            public long Sequence;
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<long, WorkerClock> Clocks = new();

        public SnowflakeIdGenerator(long workerId = 0) : this(workerId, null) { }

        /// <param name="guard">多进程部署的 workerId 租约：每发一个 Id 前确认仍持有，丢失后抛异常而不是发出可能重复的 Id。</param>
        public SnowflakeIdGenerator(long workerId, IWorkerIdGuard? guard)
        {
            _guard = guard;
            if (workerId < 0 || workerId > MaxWorkerId)
                throw new ArgumentOutOfRangeException(nameof(workerId), $"workerId 必须在 0 ~ {MaxWorkerId} 之间。");
            _workerId = workerId;
            _clock = Clocks.GetOrAdd(workerId, _ => new WorkerClock());
        }

        public object NewId(Type idType)
        {
            if (idType == typeof(long) || idType == typeof(long?)) return NextId();
            if (idType == typeof(string)) return NextId().ToString();

            throw new NotSupportedException($"SnowflakeIdGenerator 不支持主键类型 {idType}，请使用 long。");
        }

        /// <summary>
        /// 生成下一个全局唯一、基本有序的 long ID。
        /// </summary>
        public long NextId()
        {
            lock (_clock)
            {
                _guard?.EnsureHeld();
                var timestamp = CurrentTimeMillis();
                if (timestamp < _clock.LastTimestamp)
                {
                    // 时钟回拨：追平到上次时间戳，避免生成更小的 ID
                    timestamp = _clock.LastTimestamp;
                }

                if (timestamp == _clock.LastTimestamp)
                {
                    _clock.Sequence = (_clock.Sequence + 1) & SequenceMask;
                    if (_clock.Sequence == 0)
                    {
                        // 当前毫秒序列用尽，等待下一毫秒
                        timestamp = WaitNextMillis(_clock.LastTimestamp);
                    }
                }
                else
                {
                    _clock.Sequence = 0L;
                }

                _clock.LastTimestamp = timestamp;

                _guard?.EnsureHeld(); // 锁等待或序列耗尽等待期间租约可能已失效。
                return ((timestamp - Epoch) << (WorkerIdBits + SequenceBits))
                       | (_workerId << SequenceBits)
                       | _clock.Sequence;
            }
        }

        private static long WaitNextMillis(long lastTimestamp)
        {
            var timestamp = CurrentTimeMillis();
            while (timestamp <= lastTimestamp)
            {
                timestamp = CurrentTimeMillis();
            }
            return timestamp;
        }

        private static long CurrentTimeMillis() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
}
