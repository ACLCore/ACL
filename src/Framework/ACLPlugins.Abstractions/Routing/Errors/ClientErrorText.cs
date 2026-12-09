using System;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ACLPlugins.Abstractions.Routing
{
    public static class ClientErrorTextExtensions
    {
        /// <summary>映射器的分类文字（AppException 原文，其他固定文字），不含追踪号——追踪号由框架放在响应头 / error.traceId。</summary>
        public static string TextFor(this IClientErrorMapper mapper, Exception ex, ILogger? logger, string exit, string? operation = null)
        {
            ArgumentNullException.ThrowIfNull(mapper);
            var mapped = mapper.Map(ex, new ClientErrorContext(exit, operation), logger ?? NullLogger.Instance);
            return mapped.Error?.Message ?? "服务器处理请求时出错。";
        }
    }
}

namespace ACLPlugins.Abstractions.Routing
{
    public static class ClientErrorMappers
    {
        public static IClientErrorMapper Required(IClientErrorMapper? mapper)
            => mapper ?? throw new System.InvalidOperationException("IClientErrorMapper is not registered: call AddAclRuntime.");

        public static IClientErrorMapper Required(System.IServiceProvider services)
            => Required(services.GetService(typeof(IClientErrorMapper)) as IClientErrorMapper);
    }
}

namespace ACLPlugins.Abstractions.Routing
{
    public sealed record ClientReason(string Message, string Code)
    {
        /// <summary>普通业务校验（已停用、不满足条件）：INVALID_REQUEST。</summary>
        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(message))]
        public static implicit operator ClientReason?(string? message) => message == null ? null : new(message, KnownErrorCodes.InvalidRequest);
        public static ClientReason NotFound(string message) => new(message, KnownErrorCodes.NotFound);
        public static ClientReason Duplicate(string message) => new(message, KnownErrorCodes.DuplicateData);
    }

    public static class ClientReasonExtensions
    {
        /// <summary>
        /// AppException 自带码表里的码和给用户的原文，直接取（与映射器结果相同）；其他异常必须经已登记的映射器分类，没登记就失败。
        /// </summary>
        public static ClientReason ReasonFor(this IClientErrorMapper? mapper, System.Exception ex, Microsoft.Extensions.Logging.ILogger? logger, string exit, string? operation = null)
        {
            if (mapper == null && ex is AppException app) return new ClientReason(app.Message, app.Code);
            mapper = ClientErrorMappers.Required(mapper);
            var mapped = mapper.Map(ex, new ClientErrorContext(exit, operation), logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
            return new ClientReason(mapped.Error?.Message ?? "服务器处理请求时出错。", mapped.Error?.Code ?? KnownErrorCodes.InternalServerError);
        }
    }
}
