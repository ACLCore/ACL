namespace ACLPlugins.Abstractions.Routing
{
    /// <summary>
    /// 我们自己的请求参数校验不通过（筛选上限、未注册的 pageCode、缺企业等）。Message 原样返回调用方（400）。
    /// 第三方库抛的 ArgumentException 不算，映射器只返回通用消息。
    /// </summary>
    public sealed class InvalidRequestException : AppException
    {
        public InvalidRequestException(string message) : base(message, KnownErrorCodes.InvalidRequest) { }
        public InvalidRequestException(string messageTemplate, params object?[] args)
            : base(messageTemplate, KnownErrorCodes.InvalidRequest, args) { }
    }
}
