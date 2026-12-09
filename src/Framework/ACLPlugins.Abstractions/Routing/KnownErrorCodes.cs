namespace ACLPlugins.Abstractions.Routing
{
    /// <summary>
    /// 系统与 API 统一业务错误码定义（避免魔法字符串）
    /// </summary>
    public static class KnownErrorCodes
    {
        // 1. 认证与会话 (Authentication & Session)
        /// <summary>未登录 / Token 过期 / 凭证失效 (401)</summary>
        public const string Unauthorized = Unauthenticated;

        /// <summary>已登录但缺少访问/操作权限 (403)</summary>
        public const string Forbidden = "FORBIDDEN";

        /// <summary>用户不存在</summary>
        public const string UserNotFound = "USER_NOT_FOUND";

        /// <summary>用户已被停用</summary>
        public const string UserDisabled = "USER_DISABLED";

        /// <summary>用户账号已过期</summary>
        public const string UserExpired = "USER_EXPIRED";

        /// <summary>密码重试过多，账号已被锁定</summary>
        public const string UserLocked = "USER_LOCKED";

        /// <summary>密码错误</summary>
        public const string InvalidPassword = "INVALID_PASSWORD";

        /// <summary>密码强度不足</summary>
        public const string WeakPassword = "WEAK_PASSWORD";

        /// <summary>密码已过期（按系统参数的有效天数）</summary>
        public const string PasswordExpired = "PASSWORD_EXPIRED";

        /// <summary>管理员已重置密码或首次登录，须先修改密码</summary>
        public const string PasswordMustChange = "PASSWORD_MUST_CHANGE";

        /// <summary>新密码与最近几次密码相同</summary>
        public const string PasswordReused = "PASSWORD_REUSED";

        /// <summary>外部认证源（如 AD）连不上或未配置</summary>
        public const string AuthProviderUnavailable = "AUTH_PROVIDER_UNAVAILABLE";

        /// <summary>密码解密失败</summary>
        public const string DecryptFailed = "DECRYPT_FAILED";

        // 2. 路由与请求 (Routing & Request)
        /// <summary>接口端点未找到 (404)</summary>
        public const string ServiceNotFound = "SERVICE_NOT_FOUND";

        /// <summary>通用资源/实体/配置未找到</summary>
        public const string NotFound = "NOT_FOUND";

        /// <summary>参数无效 / 缺少必要参数</summary>
        public const string InvalidArgument = InvalidRequest;

        /// <summary>请求参数不合法（码表：400）</summary>
        public const string InvalidRequest = "INVALID_REQUEST";

        /// <summary>并发冲突（乐观锁、记录已被改/删）（码表：409）</summary>
        public const string Conflict = "CONFLICT";

        /// <summary>未登录（码表：401）</summary>
        public const string Unauthenticated = "UNAUTHENTICATED";

        /// <summary>输入内容不符合规则</summary>
        public const string InvalidInput = "INVALID_INPUT";

        /// <summary>参数绑定失败</summary>
        public const string ParameterBindingError = "PARAMETER_BINDING_ERROR";

        /// <summary>服务不可用</summary>
        public const string ServiceUnavailable = "SERVICE_UNAVAILABLE";

        // 3. 数据操作与业务操作 (DataOperations & Business Operations)
        /// <summary>数据验证失败</summary>
        public const string ValidationFailed = "VALIDATION_FAILED";

        /// <summary>不支持的操作类型</summary>
        public const string InvalidAction = "INVALID_ACTION";

        /// <summary>数据保存失败</summary>
        public const string SaveFailed = "SAVE_FAILED";

        /// <summary>命令执行失败</summary>
        public const string CommandFailed = "COMMAND_FAILED";

        /// <summary>该命令必须在 Blazor Circuit 页面上下文中执行</summary>
        public const string RequiresBlazorCircuit = "REQUIRES_BLAZOR_CIRCUIT";

        /// <summary>命令或批量操作执行失败</summary>
        public const string ExecuteFailed = "EXECUTE_FAILED";

        /// <summary>执行异常</summary>
        public const string ExecutionError = "EXECUTION_ERROR";

        /// <summary>执行失败</summary>
        public const string ExecutionFailed = "EXECUTION_FAILED";

        /// <summary>无效的实体属性</summary>
        public const string InvalidProperty = "INVALID_PROPERTY";

        /// <summary>未声明数据源</summary>
        public const string NoDataSource = "NO_DATA_SOURCE";

        /// <summary>数据源方法未找到</summary>
        public const string MethodNotFound = "METHOD_NOT_FOUND";

        /// <summary>方法签名不匹配</summary>
        public const string InvalidSignature = "INVALID_SIGNATURE";

        // 4. 系统内部异常 (System & Server)
        /// <summary>服务器内部未捕获异常 (500)</summary>
        public const string InternalServerError = "INTERNAL_ERROR";

        /// <summary>数据重复（数据库唯一约束冲突）</summary>
        public const string DuplicateData = "DUPLICATE";

        /// <summary>违反数据库约束（外键、检查约束、非空等）</summary>
        public const string ConstraintViolation = "CONSTRAINT_VIOLATION";

        /// <summary>通用服务端错误</summary>
        public const string ServerError = "SERVER_ERROR";
    
        public const string QueryTimeout = "QUERY_TIMEOUT";
    }
}
