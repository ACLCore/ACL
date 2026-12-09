using ACLPlugins.Core.Framework;
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Serilog;

namespace ACLPlugins.Data
{
    public static class MetadataBootstrapper
    {
        // 弱键去重：避免强引用 Type 钉住已卸载的插件程序集。
        private static readonly ConditionalWeakTable<Type, object> _initializedTypes = new();
        private static readonly object InitializedMarker = new();

        /// <summary>只登记元数据。建表由模块 <c>InitTablesIfEnabled</c> 负责。</summary>
        public static void InitializeAssembly(Assembly assembly)
        {
            if (assembly == null) return;
            RegisterEntityTypes(assembly);
            Serilog.Log.Information("[MetadataBootstrapper] Registered entities from {AssemblyName}.", assembly.GetName().Name);
        }

        public static void InitializeAllLoadedAssemblies()
        {
            foreach (var assembly in ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.EnumerateAssemblies())
            {
                try
                {
                    InitializeAssembly(assembly);
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning(ex, "[MetadataBootstrapper] Failed to auto-initialize assembly {Name}", assembly.GetName().Name);
                }
            }
        }

        private static void RegisterEntityTypes(Assembly assembly)
        {
            foreach (var type in assembly.GetTypes())
            {
                if (!type.IsClass || type.IsAbstract || !typeof(ManagedEntity).IsAssignableFrom(type)) continue;
                EntityRegistry.RegisterType(type);
                if (_initializedTypes.TryGetValue(type, out _)) continue;
                RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                _initializedTypes.AddOrUpdate(type, InitializedMarker);
            }
        }
    }
}
