using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Core.CodeRule
{
    /// <summary>
    /// 编码段公共加工：算法产出原值后，按规则项上的加工步骤依次改写。
    /// 插件 <c>services.AddTransient&lt;ICodeSegmentTransform, 你的加工&gt;()</c> 即可扩展。
    /// </summary>
    public interface ICodeSegmentTransform
    {
        /// <summary>步骤 JSON 里的 key，如 take / case / pad / replace。</summary>
        string Key { get; }

        string Name { get; }

        IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => Array.Empty<CodeRuleParamSpec>();

        string Apply(string value, CodeSegmentTransformContext context);
    }

    /// <summary>单步加工执行上下文。StepJson 为整步对象（含 key）。</summary>
    public sealed class CodeSegmentTransformContext
    {
        private static readonly JsonSerializerOptions OptionsJson = new()
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };

        public string RuleCode { get; set; } = "";
        public string StepJson { get; set; } = "";

        public T GetOptions<T>() where T : new()
        {
            if (string.IsNullOrWhiteSpace(StepJson)) return new T();
            try
            {
                return JsonSerializer.Deserialize<T>(StepJson, OptionsJson) ?? new T();
            }
            catch (JsonException)
            {
                throw new InvalidRequestException($"编码规则【{RuleCode}】的段加工参数格式不正确，请重新设置。");
            }
        }
    }

    /// <summary>界面展示用的加工目录项。</summary>
    public sealed class CodeSegmentTransformInfo
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public List<CodeRuleParamSpec> ParamSpecs { get; set; } = new();
    }

    public interface ICodeSegmentTransformCatalog
    {
        IReadOnlyList<ICodeSegmentTransform> GetAll();
    }

    public static class CodeSegmentTransforms
    {
        public static ICodeSegmentTransform? Find(IEnumerable<ICodeSegmentTransform> transforms, string? key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            foreach (var transform in transforms)
            {
                if (string.Equals(transform.Key, key, StringComparison.OrdinalIgnoreCase))
                    return transform;
            }
            return null;
        }

        /// <summary>把已注册加工整理成界面目录项（选型回填 / 参数弹窗共用）。</summary>
        public static List<CodeSegmentTransformInfo> Describe(IEnumerable<ICodeSegmentTransform> transforms) =>
            (transforms ?? Array.Empty<ICodeSegmentTransform>())
                .Select(t => new CodeSegmentTransformInfo
                {
                    Key = t.Key,
                    Name = t.Name,
                    ParamSpecs = t.GetParameterSpecs().ToList()
                })
                .ToList();

        /// <summary>按 Transforms JSON 数组依次加工；空串原样返回。</summary>
        public static string Apply(
            string value,
            string? transformsJson,
            IEnumerable<ICodeSegmentTransform> transforms,
            string ruleCode)
        {
            if (string.IsNullOrWhiteSpace(transformsJson)) return value ?? "";

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(transformsJson);
            }
            catch (JsonException)
            {
                throw new InvalidRequestException($"编码规则【{ruleCode}】的段加工配置格式不正确。");
            }

            using (doc)
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                    throw new InvalidRequestException($"编码规则【{ruleCode}】的段加工配置必须是数组。");

                var current = value ?? "";
                var index = 0;
                foreach (var step in doc.RootElement.EnumerateArray())
                {
                    index++;
                    if (step.ValueKind != JsonValueKind.Object)
                        throw new InvalidRequestException($"编码规则【{ruleCode}】第 {index} 个段加工格式不正确。");

                    var key = step.TryGetProperty("key", out var keyProp) || step.TryGetProperty("Key", out keyProp)
                        ? keyProp.GetString()
                        : null;
                    var transform = Find(transforms, key)
                        ?? throw new InvalidRequestException(
                            $"编码规则【{ruleCode}】第 {index} 个段加工「{key}」不存在，可能所在模块未加载。");

                    current = transform.Apply(current, new CodeSegmentTransformContext
                    {
                        RuleCode = ruleCode,
                        StepJson = step.GetRawText()
                    }) ?? "";
                }
                return current;
            }
        }

        /// <summary>保存时校验 Transforms JSON：空允许；非法或未知 key 拒绝。</summary>
        public static void Validate(string? transformsJson, IEnumerable<ICodeSegmentTransform> transforms, int segmentIndex)
        {
            if (string.IsNullOrWhiteSpace(transformsJson)) return;

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(transformsJson);
            }
            catch (JsonException)
            {
                throw new InvalidRequestException($"第 {segmentIndex + 1} 个编码段的加工配置格式不正确。");
            }

            using (doc)
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                    throw new InvalidRequestException($"第 {segmentIndex + 1} 个编码段的加工配置必须是数组。");

                var index = 0;
                foreach (var step in doc.RootElement.EnumerateArray())
                {
                    index++;
                    if (step.ValueKind != JsonValueKind.Object)
                        throw new InvalidRequestException($"第 {segmentIndex + 1} 个编码段的第 {index} 个加工格式不正确。");

                    var key = step.TryGetProperty("key", out var keyProp) || step.TryGetProperty("Key", out keyProp)
                        ? keyProp.GetString()
                        : null;
                    if (Find(transforms, key) == null)
                        throw new InvalidRequestException(
                            $"第 {segmentIndex + 1} 个编码段的第 {index} 个加工「{key}」不存在。");
                }
            }
        }
    }
}
