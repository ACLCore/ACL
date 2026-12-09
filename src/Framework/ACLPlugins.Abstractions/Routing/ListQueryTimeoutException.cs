using System;

namespace ACLPlugins.Abstractions.Routing
{
    public sealed class ListQueryTimeoutException : Exception
    {
        /// <summary>返回给调用方的固定文字。</summary>
        public const string ClientMessage = "查询超时，请减少筛选条件";

        public ListQueryTimeoutException(int timeoutSeconds, Exception inner)
            : base("列表查询超过语句超时 " + timeoutSeconds + " 秒", inner)
        {
            TimeoutSeconds = timeoutSeconds;
        }

        public int TimeoutSeconds { get; }
    }
}
