using System;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 乐观锁并发冲突异常。当尝试更新的数据已被其他用户修改时抛出。
    /// </summary>
    public sealed class OptimisticConcurrencyException : ACLPlugins.Abstractions.Routing.AppException
    {
        /// <summary>乐观锁：记录已被别人改过（三处共用的同一句）。</summary>
        public const string StaleDataMessage = "数据已被修改，请刷新";

        public static OptimisticConcurrencyException StaleData() => new(StaleDataMessage);

        public OptimisticConcurrencyException(string message)
            : base(message, ACLPlugins.Abstractions.Routing.KnownErrorCodes.Conflict)
        {
        }
    }
}
