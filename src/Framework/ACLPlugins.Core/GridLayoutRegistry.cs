using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Serilog;

namespace ACLPlugins.UI.Definition
{
    public interface IGridLayoutRegistry
    {
        List<FieldViewMetadata> GetSchemaFor(Type entityType);
        void RegisterSchema(Type entityType, List<FieldViewMetadata> schema);
        void ScanAssembly(System.Reflection.Assembly assembly);
    }

    public class GridLayoutRegistry : IGridLayoutRegistry
    {
        private readonly ConcurrentDictionary<string, List<FieldViewMetadata>> _schemaCache = new();

        public List<FieldViewMetadata> GetSchemaFor(Type entityType)
        {
            if (entityType != null && entityType.FullName != null && _schemaCache.TryGetValue(entityType.FullName, out var schema))
            {
                return schema;
            }
            return new List<FieldViewMetadata>();
        }

        public void RegisterSchema(Type entityType, List<FieldViewMetadata> schema)
        {
            if (entityType != null && entityType.FullName != null)
            {
                _schemaCache[entityType.FullName] = schema;
            }
        }

        public void ScanAssembly(System.Reflection.Assembly assembly)
        {
            try
            {
                Serilog.Log.Debug("[GridLayoutRegistry {HashCode}] Scanning assembly: {AssemblyName}", this.GetHashCode(), assembly.FullName);
                var types = assembly.GetTypes()
                    .Where(t => !t.IsAbstract && t.BaseType != null && t.BaseType.IsGenericType && t.BaseType.GetGenericTypeDefinition().Name == "EntityGridLayout`1").ToList();
                Serilog.Log.Debug("[GridLayoutRegistry] Found {Count} config types.", types.Count);
                foreach (var configType in types)
                {
                    var entityType = configType.BaseType.GetGenericArguments()[0];
                    var configInstance = Activator.CreateInstance(configType);
                    var getSchemaMethod = configType.GetMethod("GetGridSchema");
                    
                    if (getSchemaMethod != null)
                    {
                        var schema = (List<FieldViewMetadata>)getSchemaMethod.Invoke(configInstance, null);
                        if (entityType.FullName != null)
                        {
                            _schemaCache[entityType.FullName] = schema;
                            Serilog.Log.Information("[GridLayoutRegistry] Successfully registered schema for {EntityName}", entityType.Name);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "[GridLayoutRegistry] Failed to scan assembly {AssemblyName}: {Message}", assembly.FullName, ex.Message);
            }
        }
    }
}