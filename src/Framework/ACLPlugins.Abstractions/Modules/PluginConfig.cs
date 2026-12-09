using ACLPlugins.Abstractions;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace ACLPlugins.Abstractions
{
    [AttributeUsage(AttributeTargets.Property)]
    public class DataSourceAttribute : Attribute
    {
        public string Url { get; }
        public DataSourceAttribute(string url)
        {
            Url = url;
        }
    }
    public abstract class PluginConfig<T> where T : class, new()
    {
        public virtual T DefaultValue => new T();
    }

    public static class PluginConfigSchemaGenerator
    {
        public static object GenerateSchema(Type type)
        {
            var fields = new List<object>();
            foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var display = prop.GetCustomAttribute<DisplayAttribute>();
                var dataSource = prop.GetCustomAttribute<DataSourceAttribute>();

                if (display != null)
                {
                    fields.Add(new
                    {
                        field = char.ToLowerInvariant(prop.Name[0]) + prop.Name.Substring(1),
                        label = display.Name ?? prop.Name,
                        description = display.Description,
                        type = dataSource != null ? "select" : GetFieldType(prop.PropertyType),
                        dataSource = dataSource?.Url
                    });
                }
            }
            return new { formFields = fields };
        }

        private static string GetFieldType(Type type)
        {
            if (type == typeof(int) || type == typeof(double) || type == typeof(decimal))
                return "number";
            if (type == typeof(bool))
                return "checkbox";
            return "text";
        }
    }
}
