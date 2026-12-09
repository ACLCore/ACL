using System;
using System.Threading;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 数据权限穿透作用域上下文。
    /// 在后台定时作业、系统初始化或全量数据同步等场景下，提供基于 AsyncLocal 线程隔离的全局数据权限穿透机制。
    /// </summary>
    public static class DataAuthContext
    {
        private static readonly AsyncLocal<bool> _isLoadAll = new AsyncLocal<bool>();

        /// <summary>
        /// 当前执行线程/异步上下文中是否开启了全量穿透
        /// </summary>
        public static bool IsLoadAll => _isLoadAll.Value;

        /// <summary>会话从关到开时触发（原因, 调用位置）。已开着时不再触发。</summary>
        public static event Action<string, string>? Opened;

        /// <summary>
        /// 开启全量穿透。可嵌套，释放时恢复外层。原因必填；已开着时不再记日志。
        /// <paramref name="audit"/> 为 false 时只记 Debug。
        /// </summary>
        public static IDisposable LoadAll(string reason,
            bool audit = true,
            [System.Runtime.CompilerServices.CallerMemberName] string caller = "",
            [System.Runtime.CompilerServices.CallerFilePath] string file = "",
            [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            if (string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException("开系统会话必须说明原因。", nameof(reason));
            var outer = _isLoadAll.Value;
            if (!outer)
            {
                var where = $"{System.IO.Path.GetFileName(file)}:{line} {caller}";
                var log = Serilog.Log.ForContext(Serilog.Core.Constants.SourceContextPropertyName, "Audit");
                if (audit)
                    log.Information("系统会话开启：{Reason}（{Where}）", reason, where);
                else
                    log.Debug("系统会话开启：{Reason}（{Where}）", reason, where);
                Opened?.Invoke(reason, where);
            }
            _isLoadAll.Value = true;
            return new ScopeDisposable(() => _isLoadAll.Value = outer);
        }

        private sealed class ScopeDisposable : IDisposable
        {
            private readonly Action _onDispose;
            private bool _disposed;

            public ScopeDisposable(Action onDispose)
            {
                _onDispose = onDispose;
            }

            public void Dispose()
            {
                if (!_disposed)
                {
                    _disposed = true;
                    _onDispose();
                }
            }
        }
    }
}
