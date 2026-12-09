using System;
using System.Reflection;
using System.Collections.Concurrent;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 实体运行时网关：集中持有实体模型运行所需的外部能力抽象。
    /// 实体模型（ManagedEntity）只依赖这里的抽象接口，不直接依赖具体 ORM（SqlSugar）、UI 注册表或数据库 ID 生成，
    /// 由数据层 / 显示层在应用启动时注入各自实现，从而实现 ORM 无关与 UI 无关。
    /// </summary>
    public static class EntityRuntime
    {
        private static readonly AsyncLocal<LazyLoaderScope?> _lazyLoaderScope = new();


        /// <summary>The loader for the current operation, without the legacy global fallback.</summary>
        public static IEntityLazyLoader? CurrentLazyLoader
        {
            get
            {
                var scope = _lazyLoaderScope.Value;
                while (scope != null && scope.Disposed) scope = scope.Parent;
                _lazyLoaderScope.Value = scope;
                return scope?.Loader;
            }
        }

        /// <summary>
        /// Bind lazy queries to an operation. Call synchronously before awaiting work,
        /// and dispose after all nested operations have completed.
        /// </summary>
        public static IDisposable UseLazyLoader(IEntityLazyLoader loader)
        {
            ArgumentNullException.ThrowIfNull(loader);
            // Do not retain completed operation scopes across a long-lived caller.
            var parent = _lazyLoaderScope.Value;
            while (parent != null && parent.Disposed) parent = parent.Parent;
            var scope = new LazyLoaderScope(loader, parent);
            _lazyLoaderScope.Value = scope;
            return scope;
        }

        private sealed class LazyLoaderScope(IEntityLazyLoader loader, LazyLoaderScope? parent) : IDisposable
        {
            public IEntityLazyLoader Loader { get; } = loader;
            public LazyLoaderScope? Parent { get; } = parent;
            public bool Disposed { get; private set; }
            // The shared frame is invalidated even when disposal runs in an async callee.
            public void Dispose() => Disposed = true;
        }

        /// <summary>
        /// 校验元数据提供者（由显示层注入，例如 GridLayoutRuleMetadataProvider）。
        /// 用于实体在 SetProperty 时做必填等基础校验，而不直接依赖 UI 的 IGridLayoutRegistry。
        /// </summary>
        public static IEntityRuleMetadataProvider? RuleMetadata { get; set; }

        /// <summary>
        /// 主键 ID 生成器（由数据层注入）。服务层在保存新实体前显式调用 <see cref="NextLongId"/> 生成 ID，
        /// 取代数据库自增，使 ID 客户端可控、ORM 无关。
        /// </summary>
        public static IIdGenerator? IdGenerator { get; set; }

        /// <summary>
        /// 生成一个新的 long 主键 ID（默认 Snowflake）。服务层在插入新实体前显式调用。
        /// </summary>
        public static long NextLongId()
        {
            if (IdGenerator == null)
                throw new InvalidOperationException("EntityRuntime.IdGenerator is not initialized. Please inject it during application startup.");
            return (long)IdGenerator.NewId(typeof(long));
        }
    }
}
