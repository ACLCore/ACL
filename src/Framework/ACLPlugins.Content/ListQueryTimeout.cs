using System.Data.Common;
using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.Configuration;
using SqlSugar;

namespace ACLPlugins.Core.Content
{
    internal static class ListQueryTimeout
    {
        public const string Key = "ApiSetting:ContentListQueryTimeoutSeconds";
        public const int DefaultSeconds = 5;

        /// <summary>配置值 &lt;1 视为未配置（0 在 ADO.NET 里是不限时，不允许借配置关掉这道防线）。</summary>
        public static int Seconds(IConfiguration? configuration)
        {
            var value = configuration?.GetValue(Key, DefaultSeconds) ?? DefaultSeconds;
            return value >= 1 ? value : DefaultSeconds;
        }

        /// <summary>
        /// 跑列表查询：本次超时的令牌源（CancelAfter）与调用方令牌链接后传给每个异步调用，也挂到 Ado.CancellationToken；
        /// 同时保留 CommandTimeOut（服务器库的驱动级超时）。SQLite 的 CommandTimeout 只管锁等待，靠令牌（sqlite3_interrupt）打断。
        /// 调用方取消 → 原样抛 OperationCanceledException（不算超时）；只有我们自己的超时才包成 <see cref="ListQueryTimeoutException"/>。
        /// </summary>
        public static async Task<T> RunAsync<T>(ISqlSugarClient db, int seconds, CancellationToken callerToken, Func<CancellationToken, Task<T>> query)
        {
            callerToken.ThrowIfCancellationRequested();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken, timeout.Token);
            var ado = db.Ado;
            var previousTimeout = ado.CommandTimeOut;
            var previousToken = ado.CancellationToken;
            // 打断回调只能落在“本次列表查询独占的连接”上：池化的 sqlite3 句柄一旦归还就可能被下一个请求拿去。
            // 所以连接由这里打开并持有到回调注销之后才关（自动关闭的客户端用 OpenAlways；已开着的——事务里或调用方开的——由它的主人关，同样晚于这里）。
            // 本作用域内 PageAsync 的语句全部顺序 await，没有并发语句共用这条连接。
            SugarConnection? held = ado.Transaction == null && ado.Connection.State != System.Data.ConnectionState.Open
                ? ado.OpenAlways()
                : null;
            CancellationTokenRegistration interrupt = default;
            try
            {
                ado.CommandTimeOut = seconds;
                ado.CancellationToken = linked.Token;
                // Microsoft.Data.Sqlite 的 SqliteCommand.Cancel() 是空实现，ExecuteReaderAsync 只在开始时看一眼令牌：
                // 正在执行的语句只能靠 sqlite3_interrupt 打断。服务器库的驱动收到令牌会自己发服务端取消。
                interrupt = linked.Token.Register(static state =>
                {
                    if (state is Microsoft.Data.Sqlite.SqliteConnection { Handle: { } handle })
                        SQLitePCL.raw.sqlite3_interrupt(handle);
                }, ado.Connection);
                return await query(linked.Token);
            }
            catch (Exception ex) when (callerToken.IsCancellationRequested)
            {
                // 调用方（请求中止）取消：不是语句超时，不给 QUERY_TIMEOUT
                if (ex is OperationCanceledException) throw;
                throw new OperationCanceledException("列表查询被调用方取消", ex, callerToken);
            }
            catch (Exception ex) when (timeout.IsCancellationRequested && (IsCancellation(ex) || IsTimeout(ex)) || IsTimeout(ex))
            {
                throw new ListQueryTimeoutException(seconds, ex);
            }
            finally
            {
                // 顺序要紧：先注销回调（Dispose 会等正在执行的回调跑完，Unregister 不等），之后再迟到的取消也碰不到连接；
                // 然后还原设置，最后才关连接、把句柄还给池。linked/timeout 由 using 在方法结束时释放。
                interrupt.Dispose();
                ado.CommandTimeOut = previousTimeout;
                ado.CancellationToken = previousToken;
                held?.Dispose();
            }
        }

        /// <summary>令牌取消在各驱动里的样子：OperationCanceledException/TaskCanceledException，或 SQLite SQLITE_INTERRUPT(9)。只在我们的超时令牌已触发时才当超时。</summary>
        private static bool IsCancellation(Exception root)
        {
            for (var e = root; e != null; e = e.InnerException)
            {
                if (e is OperationCanceledException) return true;
                if (e is DbException && e.GetType().FullName == "Microsoft.Data.Sqlite.SqliteException" && Property(e, "SqliteErrorCode") is 9) return true;
            }
            return false;
        }

        /// <summary>
        /// SQL Server SqlException.Number = -2；MySqlConnector MySqlException.ErrorCode = CommandTimeoutExpired（服务端 max_execution_time 为 QueryTimeout/3024）；
        /// PostgreSQL SqlState 57014（query_canceled），Npgsql 取消失败时为内层 TimeoutException；Oracle ORA-01013（Number 1013）。
        /// </summary>
        internal static bool IsTimeout(Exception root)
        {
            for (var e = root; e != null; e = e.InnerException)
            {
                if (e is TimeoutException) return true;
                if (e is not DbException db) continue;
                if (db.SqlState == "57014") return true;
                switch (db.GetType().FullName)
                {
                    case "Microsoft.Data.SqlClient.SqlException":
                    case "System.Data.SqlClient.SqlException":
                        if (Property(db, "Number") is -2) return true;
                        break;
                    case "MySqlConnector.MySqlException":
                    case "MySql.Data.MySqlClient.MySqlException":
                        var code = Property(db, "ErrorCode")?.ToString();
                        if (code is "CommandTimeoutExpired" or "QueryTimeout" or "3024") return true;
                        break;
                    case "Oracle.ManagedDataAccess.Client.OracleException":
                        if (Property(db, "Number") is 1013) return true;
                        break;
                }
            }
            return false;
        }

        private static object? Property(object target, string name)
        {
            // 派生类可能用 new 隐藏同名属性（MySqlException.ErrorCode），取最派生的那个
            var type = target.GetType();
            while (type != null)
            {
                var p = type.GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly);
                if (p != null) return p.GetValue(target);
                type = type.BaseType;
            }
            return null;
        }
    }
}
