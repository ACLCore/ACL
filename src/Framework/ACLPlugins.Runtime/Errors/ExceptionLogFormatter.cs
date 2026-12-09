using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Text;
using System.Text.RegularExpressions;

namespace ACLPlugins.Runtime.Errors
{
    internal static class ExceptionLogFormatter
    {
        private const int MaxLayers = 16;
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(50);
        private static readonly Regex SecretKeyValueRegex = new(
            @"(?<k>Password|Pwd|Secret|ClientSecret|AccessKey|SecretKey|Token|RefreshToken|ApiKey)\s*=\s*[^;\s,'""]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
        private static readonly Regex BearerTokenRegex = new(
            @"\bBearer\s+[A-Za-z0-9\-._~+/]+=*",
            RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);

        internal static string Format(Exception root)
        {
            var sb = new StringBuilder();
            var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
            Append(sb, root, 0, seen);
            return sb.ToString();
        }

        private static void Append(StringBuilder sb, Exception ex, int depth, HashSet<Exception> seen)
        {
            if (depth >= MaxLayers || !seen.Add(ex)) return;
            var indent = new string(' ', depth * 2);
            sb.Append(indent).Append(depth == 0 ? "" : "--> ").Append(ex.GetType().FullName).Append(": ").AppendLine(Describe(ex));
            if (!string.IsNullOrEmpty(ex.StackTrace))
                foreach (var line in ex.StackTrace.Split('\n'))
                    sb.Append(indent).Append("   ").AppendLine(line.TrimEnd('\r').Trim());

            if (ex is AggregateException agg)
                foreach (var inner in agg.InnerExceptions) Append(sb, inner, depth + 1, seen);
            else if (ex.InnerException != null)
                Append(sb, ex.InnerException, depth + 1, seen);
        }

        private static string Describe(Exception ex)
        {
            if (ex is DbException db)
            {
                var c = DbErrorClassifier.Classify(db);
                var code = DbErrorClassifier.TryGetErrorCode(db);
                return code != null
                    ? $"[数据库 {c.Kind}] 码 {code} 约束 {c.Constraint ?? "-"}"
                    : $"[数据库 {c.Kind}] 约束 {c.Constraint ?? "-"}";
            }
            return SanitizeMessage(ex.Message);
        }

        internal static string SanitizeMessage(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return "-";
            try
            {
                var masked = SecretKeyValueRegex.Replace(message, "${k}=***");
                return BearerTokenRegex.Replace(masked, "Bearer ***");
            }
            catch (RegexMatchTimeoutException)
            {
                return "[消息脱敏超时]";
            }
        }

        /// <summary>异常链（含 AggregateException 各内层）上第一个数据库异常。</summary>
        internal static DbException? FindDbException(Exception root)
        {
            var stack = new Stack<Exception>();
            var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
            stack.Push(root);
            while (stack.Count > 0)
            {
                var e = stack.Pop();
                if (!seen.Add(e)) continue;
                if (e is DbException db) return db;
                if (e is AggregateException agg)
                    for (var i = agg.InnerExceptions.Count - 1; i >= 0; i--) stack.Push(agg.InnerExceptions[i]);
                else if (e.InnerException != null) stack.Push(e.InnerException);
            }
            return null;
        }
    }
}
