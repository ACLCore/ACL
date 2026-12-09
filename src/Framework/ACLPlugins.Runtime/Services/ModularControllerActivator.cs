using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;

namespace ACLPlugins.Runtime.Services
{
    public class ModularControllerActivator : IControllerActivator
    {
        private readonly PluginManager _pluginManager;

        public ModularControllerActivator(PluginManager pluginManager)
        {
            _pluginManager = pluginManager;
        }

        public object Create(ControllerContext context)
        {
            var controllerType = context.ActionDescriptor.ControllerTypeInfo.AsType();
            var assembly = controllerType.Assembly;
            
            // Find which plugin owns this controller
            var plugin = _pluginManager.GetAllPlugins().FirstOrDefault(p => p.PluginAssembly == assembly);

            if (plugin != null && plugin.RawPluginServiceProvider != null)
            {
                // 最佳实践：为每一个进入插件的 HTTP 请求，创建一个该插件专属的 DI 作用域（Scope）
                // 确保 DbContext 等 Scoped 服务做到真正的请求级隔离
                var scopeKey = $"PluginScope_{plugin.Id}";
                IServiceScope pluginScope;
                
                if (context.HttpContext.Items.TryGetValue(scopeKey, out var existingObj) && existingObj is IServiceScope existingScope)
                {
                    pluginScope = existingScope;
                }
                else
                {
                    pluginScope = plugin.RawPluginServiceProvider.CreateScope();
                    context.HttpContext.Items[scopeKey] = pluginScope;
                    
                    // 核心关键点：将这个作用域与 HTTP 请求生命周期绑定，请求结束自动释放
                    context.HttpContext.Response.RegisterForDispose(pluginScope);
                }

                // 使用“插件的 Scoped 容器”和“宿主的 Scoped 容器”组装而成的复合容器来实例化 Controller
                var compositeProvider = new CompositeServiceProvider(pluginScope.ServiceProvider, context.HttpContext.RequestServices);
                return ActivatorUtilities.CreateInstance(compositeProvider, controllerType);
            }

            // Fallback to the host's DI container for host controllers
            return ActivatorUtilities.CreateInstance(context.HttpContext.RequestServices, controllerType);
        }

        public void Release(ControllerContext context, object controller)
        {
            if (controller is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}
