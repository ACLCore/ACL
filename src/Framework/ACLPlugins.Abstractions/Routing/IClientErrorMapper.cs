using System;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Abstractions.Routing
{
    public interface IClientErrorMapper
    {
        /// <param name="exception">捕获到的异常（TargetInvocationException 会自动取内层）。</param>
        /// <param name="context">出口名、追踪号、操作描述（如 "POST /api/x"）。</param>
        /// <param name="logger">调用方自己的日志器：错误日志记在调用方的类别下。</param>
        ApiResponse Map(Exception exception, ClientErrorContext context, ILogger logger);

        /// <summary>不经异常的失败（未登录、无权限、服务暂不可用等）：同一张码表定 HTTP 状态，带当前追踪号。</summary>
        ApiResponse Failure(string message, string code);
    }

    /// <param name="Exit">出口名，写在日志前缀里，如 "ServiceExecutor"。</param>
    /// <param name="Operation">操作描述（只放方法、路径等不含数据的内容）。</param>
    public sealed record ClientErrorContext(string Exit, string? Operation);
}
