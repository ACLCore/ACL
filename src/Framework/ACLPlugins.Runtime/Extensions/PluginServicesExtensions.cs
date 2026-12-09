using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Microsoft.Extensions.DependencyInjection
{
    public static class PluginServicesExtensions
    {
        /// <summary>登记一个插件容器配置回调（追加到有序列表末尾）。第一个参数是 pluginId。</summary>
        public static IServiceCollection ConfigurePluginServices(this IServiceCollection services, Action<string, IServiceCollection> configure)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configure);
            if (services.IsReadOnly)
                throw new InvalidOperationException("ConfigurePluginServices must be called while composing the host, before Build.");

            services.PluginServicesBuilder().Add(configure);
            return services;
        }

        /// <summary>取（没有就登记）本宿主的回调列表。AddAclRuntime 总会登记它，宿主构建时（ShellHost 构造）冻结。</summary>
        internal static PluginServicesBuilder PluginServicesBuilder(this IServiceCollection services)
        {
            var builder = services
                .Where(d => d.ServiceType == typeof(PluginServicesConfigurators))
                .Select(d => d.ImplementationFactory?.Target)
                .OfType<PluginServicesBuilder>()
                .FirstOrDefault();
            if (builder == null)
            {
                builder = new PluginServicesBuilder();
                // 第一次解析（宿主构建时 ShellHost 构造）冻结；冻结后的 Add 抛异常
                services.AddSingleton(typeof(PluginServicesConfigurators), builder.Freeze);
            }
            return builder;
        }
    }

    /// <summary>组装期的回调列表；只经 <see cref="PluginServicesExtensions.ConfigurePluginServices"/> 追加。</summary>
    internal sealed class PluginServicesBuilder
    {
        private readonly List<Action<string, IServiceCollection>> _callbacks = new();
        private PluginServicesConfigurators? _frozen;

        public void Add(Action<string, IServiceCollection> configure)
        {
            if (_frozen != null)
                throw new InvalidOperationException("The host has been built; ConfigurePluginServices callbacks can no longer be added.");
            _callbacks.Add(configure);
        }

        public object Freeze(IServiceProvider _) => _frozen ??= new PluginServicesConfigurators(_callbacks.ToImmutableArray());
    }

    /// <summary>宿主 Build 时冻结的回调快照（不可变，仅宿主根容器持有）。</summary>
    internal sealed class PluginServicesConfigurators(ImmutableArray<Action<string, IServiceCollection>> callbacks)
    {
        /// <summary>对一个插件按登记顺序调用全部回调。</summary>
        public void Apply(string pluginId, IServiceCollection services)
        {
            foreach (var configure in callbacks) configure(pluginId, services);
        }
    }
}
