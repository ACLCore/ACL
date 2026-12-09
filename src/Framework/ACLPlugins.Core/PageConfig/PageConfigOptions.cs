using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.PageConfig
{
    /// <summary>
    /// 页面业务配置声明选项，用于在 PageView 中配置关联项
    /// </summary>
    public class PageConfigOptions
    {
        private static readonly JsonSerializerOptions CamelJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public string PageCode { get; set; } = string.Empty;
        public List<PageConfigDefinition> Definitions { get; } = new();

        /// <summary>
        /// 注册功能启用开关配置项
        /// </summary>
        public PageConfigOptions RegisterEnableConfig(
            string key,
            string name,
            bool defaultValue = false,
            string? description = null)
        {
            return RegisterConfig(key, name, PageConfigConstants.TypeEnable, defaultValue ? "true" : "false", description);
        }

        /// <summary>
        /// 通用配置项注册
        /// </summary>
        public PageConfigOptions RegisterConfig(
            string key,
            string name,
            string configType,
            string? defaultValue = null,
            string? description = null)
        {
            Definitions.Add(new PageConfigDefinition
            {
                PageCode = PageCode,
                ConfigKey = key,
                ConfigName = name,
                ConfigType = configType,
                DefaultValue = defaultValue,
                Description = description
            });
            return this;
        }

        /// <summary>
        /// 注册自定义业务参数：底层仍存 JSON，界面用 <see cref="CodeRuleParamSpec"/> 驱动 EntityFormBody。
        /// </summary>
        public PageConfigOptions RegisterCustomConfig(
            string key,
            string name,
            string? defaultValue,
            IEnumerable<CodeRuleParamSpec> fieldSpecs,
            string? description = null)
        {
            Definitions.Add(new PageConfigDefinition
            {
                PageCode = PageCode,
                ConfigKey = key,
                ConfigName = name,
                ConfigType = PageConfigConstants.TypeCustom,
                DefaultValue = defaultValue,
                Description = description,
                FieldSpecs = fieldSpecs?.ToList() ?? new List<CodeRuleParamSpec>()
            });
            return this;
        }

        /// <summary>
        /// 按 POCO 属性生成表单：标签优先取 <see cref="DisplayAttribute.Name"/>，编辑器按属性类型推断。
        /// </summary>
        public PageConfigOptions RegisterCustomConfig<TValue>(
            string key,
            string name,
            TValue? defaultInstance = null,
            string? description = null)
            where TValue : class, new()
        {
            var sample = defaultInstance ?? new TValue();
            var specs = BuildFieldSpecsFromType(typeof(TValue), sample);
            var defaultJson = JsonSerializer.Serialize(sample, CamelJson);
            return RegisterCustomConfig(key, name, defaultJson, specs, description);
        }

        /// <summary>
        /// 从配置 POCO 反射生成字段元数据；<see cref="DisplayAttribute.Name"/> 作为表单标签。
        /// </summary>
        public static List<CodeRuleParamSpec> BuildFieldSpecsFromType(Type type, object? sample = null)
        {
            var specs = new List<CodeRuleParamSpec>();
            foreach (var prop in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (!prop.CanRead || !prop.CanWrite || prop.GetIndexParameters().Length > 0)
                    continue;

                var propType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
                if (!IsSupportedScalar(propType))
                    continue;

                var display = prop.GetCustomAttribute<DisplayAttribute>();
                var range = prop.GetCustomAttribute<RangeAttribute>();
                var defaultAttr = prop.GetCustomAttribute<DefaultValueAttribute>();

                object? sampleVal = null;
                try { sampleVal = sample == null ? null : prop.GetValue(sample); }
                catch { /* ignore */ }

                var defaultValue = defaultAttr?.Value ?? sampleVal;
                var camel = char.ToLowerInvariant(prop.Name[0]) + prop.Name[1..];

                var spec = new CodeRuleParamSpec
                {
                    Key = prop.Name,
                    RowField = camel,
                    Label = !string.IsNullOrWhiteSpace(display?.Name) ? display!.Name! : prop.Name,
                    Placeholder = display?.Description,
                    Editor = InferEditor(propType),
                    Min = ToInt(range?.Minimum),
                    Max = ToInt(range?.Maximum),
                    DefaultValue = defaultValue?.ToString() ?? string.Empty,
                    IsRequired = prop.GetCustomAttribute<RequiredAttribute>() != null
                };

                if (propType == typeof(bool))
                {
                    spec.Options = new List<ACLPlugins.Abstractions.Extensions.EnumOption>
                    {
                        new() { Key = "true", Label = "是", RawValue = true },
                        new() { Key = "false", Label = "否", RawValue = false }
                    };
                }

                specs.Add(spec);
            }

            return specs;
        }

        private static bool IsSupportedScalar(Type type)
            => type == typeof(string)
               || type == typeof(bool)
               || type == typeof(int)
               || type == typeof(long)
               || type == typeof(short)
               || type == typeof(byte)
               || type == typeof(decimal)
               || type == typeof(double)
               || type == typeof(float);

        private static string InferEditor(Type type)
        {
            if (type == typeof(bool))
                return "select";
            if (type == typeof(string))
                return "text";
            return "number";
        }

        private static int? ToInt(object? value)
        {
            if (value == null) return null;
            try { return Convert.ToInt32(value); }
            catch { return null; }
        }
    }

    /// <summary>
    /// 强类型页面配置选项，支持 Lambda 表达式绑定目标单号属性（消灭字段名猜测）。
    /// 继承基类，可链式 RegisterEnableConfig / RegisterConfig。
    /// </summary>
    public class PageConfigOptions<TEntity> : PageConfigOptions
    {
        /// <summary>
        /// 注册单号编码规则，通过 Lambda 精确指定写入的实体字段，TargetProperty 自动提取。
        /// </summary>
        /// <example>cfg.RegisterNumberRule(p => p.No, name: "不合格审核单号编码规则")</example>
        public new PageConfigOptions<TEntity> RegisterEnableConfig(
            string key,
            string name,
            bool defaultValue = false,
            string? description = null)
        {
            base.RegisterEnableConfig(key, name, defaultValue, description);
            return this;
        }

        public new PageConfigOptions<TEntity> RegisterConfig(
            string key,
            string name,
            string configType,
            string? defaultValue = null,
            string? description = null)
        {
            base.RegisterConfig(key, name, configType, defaultValue, description);
            return this;
        }

        public new PageConfigOptions<TEntity> RegisterCustomConfig(
            string key,
            string name,
            string? defaultValue,
            IEnumerable<CodeRuleParamSpec> fieldSpecs,
            string? description = null)
        {
            base.RegisterCustomConfig(key, name, defaultValue, fieldSpecs, description);
            return this;
        }

        public new PageConfigOptions<TEntity> RegisterCustomConfig<TValue>(
            string key,
            string name,
            TValue? defaultInstance = null,
            string? description = null)
            where TValue : class, new()
        {
            base.RegisterCustomConfig(key, name, defaultInstance, description);
            return this;
        }

        public PageConfigOptions<TEntity> RegisterNumberRule<TProp>(
            Expression<Func<TEntity, TProp>> propSelector,
            string key = "OrderNoRule",
            string name = "单号编码规则",
            string? defaultValue = null,
            string? description = "单据流水号生成绑定的编码规则")
        {
            Definitions.Add(new PageConfigDefinition
            {
                PageCode = PageCode,
                ConfigKey = key,
                ConfigName = name,
                ConfigType = PageConfigConstants.TypeNumberRule,
                DefaultValue = defaultValue,
                Description = description,
                TargetProperty = PropertyName(propSelector)
            });
            return this;
        }

        private static string PropertyName<TProp>(Expression<Func<TEntity, TProp>> propSelector)
        {
            var body = propSelector.Body;
            if (body is UnaryExpression u && u.NodeType == ExpressionType.Convert)
                body = u.Operand;
            if (body is MemberExpression m)
                return m.Member.Name;
            throw new ArgumentException("RegisterNumberRule 只接受属性访问，例如 p => p.No。", nameof(propSelector));
        }
    }
}
