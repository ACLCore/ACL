using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Threading;
using Serilog;
using Serilog.Events;
using SqlSugar;

namespace ACLPlugins.Data.Services
{
    internal static class SqlExecutionLog
    {
        public const string SourceContext = "SqlExecuteLog";
        public const string SlowSqlThresholdKey = "ApiSetting:SlowSqlThresholdMs";
        public const long DefaultSlowSqlThresholdMs = 500;

        // 开始时间按异步流记录成不可变栈：SqlSugar 在同一个执行方法里先调 OnLogExecuting、执行、再调 OnLogExecuted，
        // 中间的 await 不会丢掉 AsyncLocal。嵌套语句（外层执行中又执行内层）各自压栈、各自出栈；
        // 只做整栈赋值、不原地修改，所以 Task.WhenAll 分出去的子流拿到的是各自的副本，互不串扰。
        private static readonly AsyncLocal<ImmutableStack<long>?> Started = new();

        private static ILogger Logger => Log.ForContext(Serilog.Core.Constants.SourceContextPropertyName, SourceContext);

        public static void OnExecuting(string sql, SugarParameter[] parameters)
        {
            Started.Value = (Started.Value ?? ImmutableStack<long>.Empty).Push(Stopwatch.GetTimestamp());
            var logger = Logger;
            if (!logger.IsEnabled(LogEventLevel.Debug)) return;
            logger.Debug("[SQL] {Sql} ({ParameterCount} 个参数)", sql, parameters?.Length ?? 0);
        }

        public static void OnExecuted(string sql, long slowSqlThresholdMs)
        {
            var stack = Started.Value;
            if (stack == null || stack.IsEmpty) return;
            Started.Value = stack.Pop(out var started);
            var elapsedMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (elapsedMs < slowSqlThresholdMs) return;
            Logger.Warning("[慢SQL] {ElapsedMs} ms: {Sql}", elapsedMs, sql);
        }

        public static void OnError()
        {
            var stack = Started.Value;
            if (stack == null || stack.IsEmpty) return;
            Started.Value = stack.Pop(out _);
        }
    }
}
