using System;
using System.Threading;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>
    /// 请求级授权操作边界：同一操作内复用一份授权快照（安全戳只校验一次），嵌套调用沿用外层操作。
    /// HTTP 请求随 DI 作用域自动界定，Blazor 电路由宿主在每次入站活动外层调用 <see cref="Begin"/>。
    /// </summary>
    public static class AuthorizationOperation
    {
        private static readonly AsyncLocal<Token?> _current = new();

        /// <summary>当前操作的标识；不在任何显式操作内时为 null。</summary>
        public static object? Current => _current.Value is { Disposed: false } t ? t : null;

        public static IDisposable Begin()
        {
            if (Current != null) return NoOp.Instance;
            var token = new Token();
            _current.Value = token;
            return token;
        }

        private sealed class Token : IDisposable
        {
            public bool Disposed;

            public void Dispose()
            {
                if (Disposed) return;
                Disposed = true;
                if (ReferenceEquals(_current.Value, this)) _current.Value = null;
            }
        }

        private sealed class NoOp : IDisposable
        {
            public static readonly NoOp Instance = new();
            public void Dispose() { }
        }
    }
}
