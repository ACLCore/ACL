using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;
using ACLPlugins.Core.PageConfig;

namespace ACLPlugins.Core.Foundation.PageConfig.Services
{
    public sealed class PageConfigVersionStore
    {
        private readonly ConcurrentDictionary<string, PageVersion> _versions = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>已建版本对象的页面数（诊断/测试用）。</summary>
        public int Count => _versions.Count;

        /// <summary>该页是否已有版本对象（诊断/测试用，不创建）。</summary>
        public bool Contains(string pageCode) => _versions.ContainsKey(pageCode);

        /// <summary>当前版本号。pageCode 必须已注册（调用方已校验）。</summary>
        public long Get(string pageCode) => For(pageCode).Value;

        /// <summary>版本号加一，使该页所有读者的缓存失效。</summary>
        public void Bump(string pageCode) => For(pageCode).Bump();

        private PageVersion For(string pageCode)
        {
            if (!PageConfigRegistry.IsRegistered(pageCode))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"页面 {pageCode} 未注册页面配置");
            return _versions.GetOrAdd(pageCode, static _ => new PageVersion());
        }

        // 没走 DI、直接 new PageConfigService(4 参) 的调用方（测试、工具）：按 IMemoryCache 实例共用一张表，
        // 与缓存项同生命周期；DI 下 IMemoryCache 也是单例，所以语义一致。不同宿主/外壳的缓存实例不同，互不串。
        private static readonly ConditionalWeakTable<object, PageConfigVersionStore> ByCache = new();

        internal static PageConfigVersionStore ForCache(object cache) => ByCache.GetValue(cache, _ => new PageConfigVersionStore());

        private sealed class PageVersion
        {
            private long _value;
            public long Value => Interlocked.Read(ref _value);
            public void Bump() => Interlocked.Increment(ref _value);
        }
    }
}
