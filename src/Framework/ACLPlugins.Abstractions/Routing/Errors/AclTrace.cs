using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace ACLPlugins.Abstractions.Routing
{
    public static class AclTrace
    {
        /// <summary>当前操作的追踪号；不在任何操作里时为 null（不自造）。</summary>
        public static string? CurrentId => Activity.Current?.TraceId.ToHexString();

        /// <summary>操作入口：起一个新的根 Activity（不挂在任何外来父级上），Dispose 时停止并恢复外层。</summary>
        public static IDisposable StartOperation(string name)
        {
            var outer = Activity.Current;
            Activity.Current = null;
            var activity = new Activity(name).SetIdFormat(ActivityIdFormat.W3C).Start();
            return new Scope(activity, outer);
        }

        /// <summary>可被入口直接调用的边界（服务执行器）：已在某个操作里就沿用它，否则本身就是入口、起一个根 Activity。</summary>
        public static IDisposable? StartOperationIfNone(string name)
            => Activity.Current == null ? StartOperation(name) : null;

        /// <summary>边界（PluginRoutingMiddleware、CommandDispatcher）唯一的填写点：结果需要追踪号且还没有时填当前 TraceId。</summary>
        public static void Stamp(object? value)
        {
            if (value is ITraceIdCarrier c && c.NeedsTraceId && string.IsNullOrEmpty(c.TraceId))
                c.TraceId = CurrentId;
        }

        private sealed class Scope(Activity activity, Activity? outer) : IDisposable
        {
            public void Dispose()
            {
                activity.Stop();
                Activity.Current = outer;
            }
        }
    }

    /// <summary>带追踪号的结果（导入结果、批量追加结果、命令结果）：由边界经 <see cref="AclTrace.Stamp"/> 填写。</summary>
    public interface ITraceIdCarrier
    {
        bool NeedsTraceId { get; }
        string? TraceId { get; set; }
    }

    /// <summary>不认任何入站追踪头：一处关掉 ASP.NET 的入站传播。</summary>
    public sealed class NoInboundTracePropagator : DistributedContextPropagator
    {
        public override IReadOnlyCollection<string> Fields { get; } = Array.Empty<string>();
        public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter) { }
        public override void ExtractTraceIdAndState(object? carrier, PropagatorGetterCallback? getter, out string? traceId, out string? traceState) { traceId = null; traceState = null; }
        public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(object? carrier, PropagatorGetterCallback? getter) => null;
    }
}
