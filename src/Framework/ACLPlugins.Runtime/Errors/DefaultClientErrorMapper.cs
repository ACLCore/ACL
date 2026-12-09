using System;
using System.Diagnostics;
using System.Reflection;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Runtime.Errors
{
    public sealed class DefaultClientErrorMapper : IClientErrorMapper
    {
        public ApiResponse Map(Exception exception, ClientErrorContext context, ILogger logger)
        {
            ArgumentNullException.ThrowIfNull(exception);
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(logger);

            var realEx = exception is TargetInvocationException tie && tie.InnerException != null
                ? tie.InnerException
                : exception;
            // 追踪号就是当前 Activity 的 TraceId（入口起的根 Activity），不由出口传入
            var traceId = AclTrace.CurrentId;
            var operation = context.Operation ?? "-";

            // 不把异常对象交给日志（Serilog/ILogger 会写 ToString()，里面有原始消息）；逐层写类型、净化说明和堆栈
            var chain = ExceptionLogFormatter.Format(exception);

            // 列表查询语句超时：先于数据库异常分类判断（内层就是数据库异常），给固定分类文字，不出数据库原文
            if (FindListTimeout(exception) is { } timeout)
            {
                logger.LogError("[{Exit}] traceId={TraceId} {Operation} 列表查询超时（{TimeoutSeconds} 秒）\n{ExceptionChain}",
                    context.Exit, traceId, operation, timeout.TimeoutSeconds, chain);
                return Failure(UiText.T(ListQueryTimeoutException.ClientMessage), KnownErrorCodes.QueryTimeout, traceId, null);
            }

            var db = ExceptionLogFormatter.FindDbException(realEx);
            if (db != null)
            {
                var c = DbErrorClassifier.Classify(db);
                logger.LogError("[{Exit}] traceId={TraceId} {Operation} 数据库异常 {ExceptionType}（{DbErrorKind}），约束 {Constraint}\n{ExceptionChain}",
                    context.Exit, traceId, operation, db.GetType().Name, c.Kind, c.Constraint ?? "-", chain);
                return Failure(UiText.T(c.Message), c.ErrorCode, traceId, null);
            }

            if (realEx is ForbiddenException { PermissionCode: not null } denied)
            {
                logger.LogWarning("[{Exit}] traceId={TraceId} {Operation} 无权限：缺少 {Permission}（实体 {Entity}）",
                    context.Exit, traceId, operation, denied.PermissionCode, denied.Entity ?? "-");
            }
            else if (realEx is AppException app)
            {
                logger.LogWarning("[{Exit}] traceId={TraceId} {Operation} 业务异常 {ExceptionType}（{ErrorCode}）：{Message}",
                    context.Exit, traceId, operation, realEx.GetType().Name, app.Code, ExceptionLogFormatter.SanitizeMessage(app.Message));
            }
            else
            {
                logger.LogError("[{Exit}] traceId={TraceId} 执行请求 {Operation} 异常 {ExceptionType}\n{ExceptionChain}",
                    context.Exit, traceId, operation, realEx.GetType().Name, chain);
            }

            if (realEx is AppException appEx)
            {
                var owner = ResolveThrowOwnerAssembly(appEx);
                var localizedMsg = LocalizeAppException(owner, appEx);
                return Failure(localizedMsg, appEx.Code, traceId, null);
            }

            // 分类文字不带追踪号：追踪号只在响应体 error.traceId
            return Failure(UiText.T(GenericMessage), KnownErrorCodes.InternalServerError, traceId, null);
        }

        /// <summary>未知异常给调用方的固定文字。</summary>
        public const string GenericMessage = "服务器处理请求时出错，请联系管理员。";

        private static Assembly? ResolveThrowOwnerAssembly(Exception ex)
        {
            var decl = ex.TargetSite?.DeclaringType;
            if (decl == null) return null;
            var asm = decl.Assembly;
            if (asm == typeof(AppException).Assembly)
            {
                var trace = new StackTrace(ex, fNeedFileInfo: false);
                for (var i = 0; i < trace.FrameCount; i++)
                {
                    var frameAsm = trace.GetFrame(i)?.GetMethod()?.DeclaringType?.Assembly;
                    if (frameAsm != null && frameAsm != typeof(AppException).Assembly)
                        return frameAsm;
                }
            }
            return asm;
        }

        private static string LocalizeAppException(Assembly? owner, AppException app)
        {
            if (app.MessageArgs.Length == 0)
            {
                return UiText.T(owner, app.Message);
            }

            var translatedArgs = new object?[app.MessageArgs.Length];
            for (var i = 0; i < app.MessageArgs.Length; i++)
            {
                if (app.MessageArgs[i] is string strArg && !string.IsNullOrEmpty(strArg))
                {
                    translatedArgs[i] = UiText.T(owner, strArg);
                }
                else
                {
                    translatedArgs[i] = app.MessageArgs[i];
                }
            }

            return UiText.T(owner, app.MessageTemplate, translatedArgs);
        }

        private static ListQueryTimeoutException? FindListTimeout(Exception root)
        {
            for (var e = root; e != null; e = e.InnerException)
            {
                if (e is ListQueryTimeoutException t) return t;
                if (e is AggregateException agg)
                    foreach (var inner in agg.InnerExceptions)
                        if (FindListTimeout(inner) is { } found) return found;
            }
            return null;
        }

        public ApiResponse Failure(string message, string code) => Failure(UiText.T(message), code, AclTrace.CurrentId, null);

        private static ApiResponse Failure(string message, string code, string? traceId, string? exceptionText)
        {
            var response = ApiResponse.Failure(message, errorCode: code);
            response.Error!.TraceId = traceId;
            response.Error.Exception = exceptionText;
            response.Error.HttpStatus = ErrorStatusTable.For(code);
            return response;
        }
    }
}
