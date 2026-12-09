using System;
using System.Globalization;

namespace ACLPlugins.Abstractions.Routing
{
    public abstract class AppException : Exception
    {
        protected AppException(string message, string code) : base(message)
        {
            Code = code;
            MessageTemplate = message ?? string.Empty;
            MessageArgs = Array.Empty<object?>();
        }

        protected AppException(string messageTemplate, string code, object?[]? args)
            : base(FormatDefault(messageTemplate, args))
        {
            Code = code;
            MessageTemplate = messageTemplate ?? string.Empty;
            MessageArgs = args is { Length: > 0 } ? args : Array.Empty<object?>();
        }

        /// <summary>错误码（KnownErrorCodes 中的码表值），映射器据此给 HTTP 状态。</summary>
        public string Code { get; }

        /// <summary>PO 翻译用的消息模板（未传参数时等于 Message）。</summary>
        public string MessageTemplate { get; }

        /// <summary>模板格式化参数（无参数时为空数组）。</summary>
        public object?[] MessageArgs { get; }

        private static string FormatDefault(string template, object?[]? args)
        {
            if (string.IsNullOrEmpty(template) || args == null || args.Length == 0)
                return template ?? string.Empty;
            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, args);
            }
            catch (FormatException)
            {
                return template;
            }
        }
    }

    // 固定的一组 AppException 子类：每个对应码表一行（码→HTTP 状态只在 Runtime 的 ErrorStatusTable）。
    // 业务代码按语义选类型，不要再派生新的“同义”类型。

    /// <summary>要找的记录/资源不存在（NOT_FOUND）。</summary>
    public sealed class NotFoundException : AppException
    {
        public NotFoundException(string message) : base(message, KnownErrorCodes.NotFound) { }
        public NotFoundException(string messageTemplate, params object?[] args)
            : base(messageTemplate, KnownErrorCodes.NotFound, args) { }
    }

    /// <summary>无权、越过组织/数据范围（FORBIDDEN）。</summary>
    public sealed class ForbiddenException : AppException
    {
        /// <summary>按 Id 读改删时记录不存在或不在当前用户的数据范围内（两种情况故意不区分，防探测）。</summary>
        public const string OutOfScopeMessage = "记录不存在或不在你的数据范围内。";

        public ForbiddenException(string message) : base(message, KnownErrorCodes.Forbidden) { }
        public ForbiddenException(string messageTemplate, params object?[] args)
            : base(messageTemplate, KnownErrorCodes.Forbidden, args) { }

        /// <summary>缺少功能权限时给客户端的唯一文字：不带权限码、不带实体名。</summary>
        public const string NoPermissionMessage = "无权限";

        /// <summary>缺少的权限码与实体：只进服务端日志（映射器写），不进响应。</summary>
        public string? PermissionCode { get; private init; }
        public string? Entity { get; private init; }

        /// <summary>缺少功能权限（FORBIDDEN）。客户端只见「无权限」；权限码与实体由映射器写进服务端日志。</summary>
        public static ForbiddenException NoPermission(string permissionCode, string? entity)
            => new(NoPermissionMessage) { PermissionCode = permissionCode, Entity = entity };

        /// <summary>统一的“不在数据范围内”。</summary>
        public static ForbiddenException OutOfScope() => new(OutOfScopeMessage);

        /// <summary>越过组织/数据范围、需要说明具体是哪一种范围的场景（FORBIDDEN）。</summary>
        public static ForbiddenException OutOfScope(string message) => new(message);

        /// <summary>系统维护的只读表：页面 / 通用 CRUD 的写入一律挡掉。</summary>
        public static ForbiddenException SystemMaintained(string what)
            => new("{0}，不能新增、修改或删除。", what);
    }

    /// <summary>并发冲突：客户端拿的是过期状态（已被改、已被删、正在被其他操作执行）（CONFLICT）。</summary>
    public sealed class ConflictException : AppException
    {
        public ConflictException(string message) : base(message, KnownErrorCodes.Conflict) { }
        public ConflictException(string messageTemplate, params object?[] args)
            : base(messageTemplate, KnownErrorCodes.Conflict, args) { }
    }

    /// <summary>与库里已有数据重复（唯一键、编码已被占用）（DUPLICATE）。同一次提交内部的重复用 InvalidRequestException。</summary>
    public sealed class DuplicateException : AppException
    {
        public DuplicateException(string message) : base(message, KnownErrorCodes.DuplicateData) { }
        public DuplicateException(string messageTemplate, params object?[] args)
            : base(messageTemplate, KnownErrorCodes.DuplicateData, args) { }

        /// <summary>统一的“{什么} {值} 已存在。”（编码、单号与库里已有记录重复）。</summary>
        public static DuplicateException AlreadyExists(string what, string? value)
            => new("{0} {1} 已存在。", what, value);
    }

    /// <summary>没有登录身份（UNAUTHENTICATED）。</summary>
    public sealed class UnauthenticatedException : AppException
    {
        public UnauthenticatedException(string message) : base(message, KnownErrorCodes.Unauthenticated) { }
        public UnauthenticatedException(string messageTemplate, params object?[] args)
            : base(messageTemplate, KnownErrorCodes.Unauthenticated, args) { }
    }
}
