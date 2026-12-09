using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Runtime.Services
{
    /// <summary>
    /// Blazor 的组件路由表在启动时按当时已加载的插件程序集建一次：
    /// 之后热加载进来的插件页面匹配不到路由，直接 404。
    /// 这里在每次插件重载后按当前活动插件程序集重建这张表，和 MVC 控制器走
    /// <see cref="MyActionDescriptorChangeProvider"/> 是同一件事。
    /// </summary>
    public sealed class RazorComponentEndpointRefresher : IDisposable
    {
        private readonly object Gate = new();
        private object? _dataSource;
        private FieldInfo? _actionsField;
        private MethodInfo? _updateMethod;
        private IList? _rootActions;
        private INotifyCollectionChanged? _composite;
        private NotifyCollectionChangedEventHandler? _onChanged;
        private bool _disposed;

        /// <summary>从终结点数据源里找到组件路由表，记下它。MapRazorComponents 之后调用一次。</summary>
        /// <summary>
        /// 组件路由表不在 DI 里，而是第一次有请求时才放进路由的复合数据源。
        /// 这里订上那个集合：放进来的瞬间接住它。
        /// </summary>
        public bool Attach(IEnumerable<EndpointDataSource> dataSources, ILogger? logger = null)
        {
            var composite = dataSources
                .Select(s => s.GetType().GetProperty("DataSources")?.GetValue(s))
                .OfType<INotifyCollectionChanged>()
                .FirstOrDefault();
            if (composite == null)
            {
                logger?.LogWarning("没有找到路由数据源集合，热加载的插件页面将无法路由");
                return false;
            }

            lock (Gate)
            {
                if (_disposed) return false;
                if (_composite != null && _onChanged != null) _composite.CollectionChanged -= _onChanged;
                _composite = composite;
                _onChanged = (_, _) => TryBind(Enumerate(composite), logger);
                composite.CollectionChanged += _onChanged;
            }
            TryBind(Enumerate(composite), logger);
            return true;
        }

        private void TryBind(IEnumerable<EndpointDataSource> sources, ILogger? logger)
        {
            if (_dataSource != null) return;
            var source = sources.FirstOrDefault(s =>
                s.GetType().Name.StartsWith("RazorComponentEndpointDataSource", StringComparison.Ordinal));
            if (source == null) return;

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var actionsField = source.GetType().GetField("_componentApplicationBuilderActions", flags);
            var updateMethod = source.GetType().GetMethod("UpdateEndpoints", flags);
            if (actionsField == null || updateMethod == null)
            {
                logger?.LogWarning("组件路由表的内部结构与预期不符，热加载的插件页面将无法路由");
                return;
            }

            lock (Gate)
            {
                if (_disposed || _dataSource != null) return;
                _actionsField = actionsField;
                _updateMethod = updateMethod;
                _dataSource = source;
            }
            logger?.LogInformation("已接上组件路由表，插件重载时会自动重建页面路由");
        }

        private static IEnumerable<EndpointDataSource> Enumerate(object collection) =>
            ((System.Collections.IEnumerable)collection).Cast<EndpointDataSource>();

        /// <summary>用当前活动插件的程序集重建组件路由表。插件重载提交后调用。</summary>
        public void Refresh(IEnumerable<Assembly> pluginAssemblies, ILogger? logger = null)
        {
            if (_dataSource == null || _actionsField == null || _updateMethod == null) return;

            lock (Gate)
            {
                if (_disposed || _dataSource == null) return;
                var actions = (IList)_actionsField.GetValue(_dataSource)!;
                // 第一条是 MapRazorComponents 登记的宿主应用（/view、/plugin-manager 都在这里）。
                // 只替换后面由 AddAdditionalAssemblies 追加的插件程序集，宿主页面要留着。
                if (_rootActions == null)
                {
                    _rootActions = new List<object>();
                    if (actions.Count > 0)
                    {
                        _rootActions.Add(actions[0]!);
                    }
                }

                actions.Clear();
                foreach (var rootAction in _rootActions)
                {
                    actions.Add(rootAction);
                }

                foreach (var assembly in pluginAssemblies.Where(a => a != null).Distinct())
                {
                    var captured = assembly;
                    actions.Add(CreateAddAssemblyAction(captured));
                }

                _updateMethod.Invoke(_dataSource, null);
            }

            logger?.LogInformation("组件路由表已按当前插件重建");
        }

        private Delegate CreateAddAssemblyAction(Assembly assembly)
        {
            var builderType = _actionsField!.FieldType.GenericTypeArguments[0].GenericTypeArguments[0];
            var method = builderType.GetMethod("AddAssembly", new[] { typeof(Assembly) })!;
            var call = typeof(RazorComponentEndpointRefresher)
                .GetMethod(nameof(AddAssembly), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(builderType);
            return (Delegate)call.Invoke(null, new object[] { method, assembly })!;
        }

        public void Dispose()
        {
            lock (Gate)
            {
                if (_disposed) return;
                _disposed = true;
                if (_composite != null && _onChanged != null) _composite.CollectionChanged -= _onChanged;
                _composite = null;
                _onChanged = null;
                _dataSource = null;
                _rootActions = null;
                _actionsField = null;
                _updateMethod = null;
            }
        }

        private static Action<TBuilder> AddAssembly<TBuilder>(MethodInfo addAssembly, Assembly assembly) =>
            builder => addAssembly.Invoke(builder, new object[] { assembly });
    }
}
