using ACLPlugins.Abstractions.Routing;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using System.Text.Json;

namespace ACLPlugins.Runtime.Routing.Services
{
    /// <summary>
    /// 默认参数绑定器实现
    /// </summary>
    public class DefaultParameterBinder : IParameterBinder
    {
        private readonly ILogger<DefaultParameterBinder> _logger;

        public DefaultParameterBinder(ILogger<DefaultParameterBinder> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public Task<ParameterBindingResult> BindParametersAsync(
            ApiFunctionInfo function,
            IDictionary<string, object?> requestParameters,
            string? rawJsonBody = null)
        {
            if (function == null) throw new ArgumentNullException(nameof(function));
            var methodParams = function.MethodInfo.GetParameters();

            if (methodParams.Length == 0)
            {
                return Task.FromResult(ParameterBindingResult.Succeeded(Array.Empty<object?>()));
            }

            var bound = new object?[methodParams.Length];
            var errors = new List<ParameterBindingError>();

            for (int i = 0; i < methodParams.Length; i++)
            {
                var p = methodParams[i];
                var pName = p.Name ?? $"arg{i}";
                var pType = p.ParameterType;

                try
                {
                    // 1. 尝试从 Route/Query 字典中按名称匹配
                    if (requestParameters != null && TryGetCaseInsensitive(requestParameters, pName, out var paramVal) && paramVal != null)
                    {
                        bound[i] = ConvertValue(paramVal, pType);
                        continue;
                    }

                    // 2. 如果是复杂引用类型且提供了 rawJsonBody，尝试 JSON 反序列化
                    if (!IsSimpleType(pType) && !string.IsNullOrWhiteSpace(rawJsonBody))
                    {
                        var deserialized = JsonSerializer.Deserialize(rawJsonBody, pType, ACLPlugins.Abstractions.Json.AclJsonDefaults.OptionsFor(pType));
                        bound[i] = deserialized;
                        continue;
                    }

                    // 3. 检查是否有默认值
                    if (p.HasDefaultValue)
                    {
                        bound[i] = p.DefaultValue;
                        continue;
                    }

                    // 4. 可空类型设为 null，非可空值类型设为默认值
                    if (!pType.IsValueType || Nullable.GetUnderlyingType(pType) != null)
                    {
                        bound[i] = null;
                    }
                    else
                    {
                        bound[i] = Activator.CreateInstance(pType);
                    }
                }
                catch (Exception ex) when (ex is not AppException)
                {
                    _logger.LogWarning(ex, "[ParameterBinder] 参数 {ParamName} 绑定失败", pName);
                    errors.Add(new ParameterBindingError
                    {
                        ParameterName = pName,
                        ErrorMessage = "参数绑定失败，请检查输入。"
                    });
                }
            }

            if (errors.Count > 0)
            {
                return Task.FromResult(new ParameterBindingResult
                {
                    Success = false,
                    Errors = errors
                });
            }

            return Task.FromResult(ParameterBindingResult.Succeeded(bound));
        }

        private static bool TryGetCaseInsensitive(IDictionary<string, object?> dict, string key, out object? value)
        {
            if (dict.TryGetValue(key, out value)) return true;

            foreach (var kvp in dict)
            {
                if (string.Equals(kvp.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = kvp.Value;
                    return true;
                }
            }

            value = null;
            return false;
        }

        private static object? ConvertValue(object value, Type targetType)
        {
            if (value == null) return null;

            var actualTarget = Nullable.GetUnderlyingType(targetType) ?? targetType;

            if (actualTarget.IsInstanceOfType(value))
            {
                return value;
            }

            if (actualTarget == typeof(Guid))
            {
                return Guid.Parse(value.ToString()!);
            }

            if (actualTarget.IsEnum)
            {
                return Enum.Parse(actualTarget, value.ToString()!, ignoreCase: true);
            }

            if (value is JsonElement jsonElem)
            {
                return JsonSerializer.Deserialize(jsonElem.GetRawText(), targetType, ACLPlugins.Abstractions.Json.AclJsonDefaults.OptionsFor(targetType));
            }

            if (!actualTarget.Assembly.IsCollectible)
            {
                var converter = TypeDescriptor.GetConverter(actualTarget);
                if (converter.CanConvertFrom(value.GetType()))
                {
                    return converter.ConvertFrom(value);
                }
            }

            return Convert.ChangeType(value, actualTarget);
        }

        private static bool IsSimpleType(Type type)
        {
            var underlying = Nullable.GetUnderlyingType(type) ?? type;
            return underlying.IsPrimitive
                || underlying.IsEnum
                || underlying == typeof(string)
                || underlying == typeof(decimal)
                || underlying == typeof(DateTime)
                || underlying == typeof(DateTimeOffset)
                || underlying == typeof(TimeSpan)
                || underlying == typeof(Guid);
        }
    }
}
