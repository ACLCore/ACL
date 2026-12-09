using System.Threading;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>
    /// 本进程内授权相关数据的变更代号：改密、强制下线（安全戳轮换）、账号到期、权限缓存失效都递增它。
    /// 授权快照记住建立时的代号，代号变了就重新取，同一操作内也立即生效。
    /// 其他节点不共享这个代号；跨节点的撤销靠快照只活一次操作（见 <see cref="AuthorizationOperation"/>）。
    /// </summary>
    public static class AuthorizationChanges
    {
        private static long _generation;

        public static long Generation => Interlocked.Read(ref _generation);

        public static void Notify() => Interlocked.Increment(ref _generation);
    }
}
