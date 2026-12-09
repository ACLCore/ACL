using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.CodeRule;
using ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms;
using Microsoft.Extensions.Caching.Memory;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.CodeRule.Services
{
    public class AlgorithmInfo
    {
        public string ClassName { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Source { get; set; } = "";
        public List<CodeRuleParamSpec> ParamSpecs { get; set; } = new();
    }

    /// <summary>规则元数据缓存：头 + 有序明细 + 预解析参数。</summary>
    public sealed class CachedCodeRule
    {
        public long Id { get; init; }
        public string Code { get; init; } = "";
        public IReadOnlyList<CachedCodeRuleDetail> Details { get; init; } = Array.Empty<CachedCodeRuleDetail>();
    }

    public sealed class CachedCodeRuleDetail
    {
        public string AlgorithmClassName { get; init; } = "";
        public int SortOrder { get; init; }
        public string Parameters { get; init; } = "";
        public string Transforms { get; init; } = "";
        public object? ParsedOptions { get; init; }
    }

    public class CodeRuleService
    {
        public const string CacheKeyPrefix = "coderule:meta:";
        /// <summary>一次批量发号上限（工单打码等场景）。</summary>
        public const int MaxBatchCount = 100_000;
        private static readonly TimeSpan CacheTtl = TimeSpan.FromHours(1);

        private readonly ISequenceProvider _sequenceProvider;
        private readonly ISqlSugarClient _db;
        private readonly IEnumerable<ICodeRuleAlgorithm> _algorithms;
        private readonly IEnumerable<ICodeSegmentTransform> _transforms;
        private readonly IMemoryCache _cache;

        public CodeRuleService(
            ISequenceProvider sequenceProvider,
            ISqlSugarClient db,
            IEnumerable<ICodeRuleAlgorithm> algorithms,
            IMemoryCache? cache = null,
            IEnumerable<ICodeSegmentTransform>? transforms = null)
        {
            _sequenceProvider = sequenceProvider;
            _db = db;
            _algorithms = algorithms;
            _transforms = transforms ?? Array.Empty<ICodeSegmentTransform>();
            _cache = cache ?? new MemoryCache(new MemoryCacheOptions());
        }

        public List<AlgorithmInfo> GetAvailableAlgorithms()
        {
            return _algorithms.Select(a => new AlgorithmInfo
            {
                ClassName = a.GetType().FullName ?? a.GetType().Name,
                Name = a.Name,
                Description = a.Description,
                Source = a.GetType().Assembly.GetName().Name ?? "Unknown",
                ParamSpecs = a.GetParameterSpecs().ToList()
            }).ToList();
        }

        public List<CodeSegmentTransformInfo> GetAvailableTransforms()
            => CodeSegmentTransforms.Describe(_transforms);

        public void InvalidateCache(string? ruleCode)
        {
            if (string.IsNullOrWhiteSpace(ruleCode)) return;
            _cache.Remove(CacheKeyPrefix + ruleCode.Trim());
        }

        public async Task InvalidateCacheByRuleIdAsync(long ruleId)
        {
            if (ruleId <= 0) return;
            var rule = await _db.Queryable<global::ACL.SharedEntities.CodeRule>()
                .InSingleAsync(ruleId);
            if (rule != null && !string.IsNullOrWhiteSpace(rule.Code))
                InvalidateCache(rule.Code);
        }

        /// <param name="entity">正在发号的业务单据，编码段可从中取字段（如工单产线）。</param>
        public async Task<string> GenerateCodeAsync(
            string ruleCode,
            DateTime? businessDate = null,
            object? entity = null,
            string? orgId = null)
        {
            var codes = await GenerateCoreAsync(ruleCode, count: 1, generateReal: true, businessDate, entity, orgId);
            return codes.Count > 0 ? codes[0] : "";
        }

        public async Task<string> PreviewCodeAsync(string ruleCode, object? entity = null, string? orgId = null)
        {
            var codes = await GenerateCoreAsync(ruleCode, count: 1, generateReal: false, businessDate: null, entity, orgId);
            return codes.Count > 0 ? codes[0] : "";
        }

        /// <summary>
        /// 一次占 <paramref name="count"/> 个连续流水并拼出完整编码（工单打条码等）。
        /// </summary>
        public Task<IReadOnlyList<string>> GenerateCodesAsync(
            string ruleCode,
            int count,
            DateTime? businessDate = null,
            object? entity = null,
            string? orgId = null)
        {
            if (count < 1)
                throw new InvalidRequestException("count 必须 ≥ 1");
            if (count > MaxBatchCount)
                throw new InvalidRequestException($"一次最多生成 {MaxBatchCount} 个编码。");
            return GenerateCoreAsync(ruleCode, count, generateReal: true, businessDate, entity, orgId);
        }

        /// <summary>
        /// 编码的校验位是否正确。规则末段不是校验段时没有可校验的内容，返回 true。
        /// </summary>
        public async Task<bool> VerifyCheckDigitAsync(string ruleCode, string? code)
        {
            if (string.IsNullOrWhiteSpace(ruleCode))
                throw new InvalidRequestException("规则编号不能为空。");
            var cached = await GetCachedRuleAsync(ruleCode.Trim())
                ?? throw new NotFoundException($"编码规则【{ruleCode}】不存在。");
            if (cached.Details.Count == 0) return true;

            var last = cached.Details[^1];
            var algorithm = RequireAlgorithm(cached.Code, last, cached.Details.Count - 1);
            if (algorithm is not CheckDigitAlgorithm check) return true;
            return check.Verify(code?.Trim());
        }

        /// <summary>单条 / 预览 / 批量共用的发号编排。</summary>
        private async Task<IReadOnlyList<string>> GenerateCoreAsync(
            string ruleCode,
            int count,
            bool generateReal,
            DateTime? businessDate,
            object? entity,
            string? orgId)
        {
            if (string.IsNullOrWhiteSpace(ruleCode))
                return Array.Empty<string>();
            ruleCode = ruleCode.Trim();

            var cached = await GetCachedRuleAsync(ruleCode);
            if (cached == null || cached.Details.Count == 0)
                return Array.Empty<string>();

            var effectiveDate = businessDate ?? DateTime.Now;
            var segments = cached.Details
                .Select((detail, index) => (Detail: detail, Algorithm: RequireAlgorithm(ruleCode, detail, index)))
                .ToList();

            CodeRuleAlgorithmContext NewContext(CachedCodeRuleDetail detail) => new()
            {
                Parameters = detail.Parameters,
                ParsedOptions = detail.ParsedOptions,
                RuleCode = ruleCode,
                BusinessDate = effectiveDate,
                Entity = entity,
                OrgId = orgId,
                IsPreview = !generateReal
            };

            var fixedValues = new string[segments.Count];
            for (var i = 0; i < segments.Count; i++)
            {
                var (detail, algorithm) = segments[i];
                if (algorithm.Role == CodeRuleAlgorithmRole.Check)
                {
                    if (i != segments.Count - 1)
                        throw new InvalidRequestException($"编码规则【{ruleCode}】的校验码段必须放在最后一段。");
                    continue;
                }
                if (algorithm.RequiresCollectedResetKey) continue;

                fixedValues[i] = FinishSegment(algorithm.Generate(NewContext(detail)) ?? "", detail, ruleCode);
            }

            var seqFirst = new int[segments.Count];
            var seqOpts = new SequenceOptions?[segments.Count];
            var seqOrder = 0;
            for (var i = 0; i < segments.Count; i++)
            {
                var (detail, algorithm) = segments[i];
                if (!algorithm.RequiresCollectedResetKey) continue;

                seqOrder++;
                var opts = detail.ParsedOptions as SequenceOptions
                    ?? SequenceOptions.Parse(detail.Parameters);
                seqOpts[i] = opts;
                if (!generateReal)
                {
                    seqFirst[i] = 1;
                    continue;
                }

                var bucket = seqOrder > 1 ? $"{ruleCode}_{seqOrder}" : ruleCode;
                var bucketKey = SequenceAlgorithm.ResolveResetKey(opts, NewContext(detail));
                seqFirst[i] = _sequenceProvider.GetNextRange(bucket, bucketKey, count);
            }

            var codes = new string[count];
            for (var n = 0; n < count; n++)
            {
                var values = (string[])fixedValues.Clone();
                var result = new StringBuilder();
                for (var i = 0; i < segments.Count; i++)
                {
                    var (detail, algorithm) = segments[i];
                    if (algorithm.Role == CodeRuleAlgorithmRole.Check)
                    {
                        var context = NewContext(detail);
                        context.AccumulatedResult = result.ToString();
                        values[i] = FinishSegment(algorithm.Generate(context) ?? "", detail, ruleCode);
                    }
                    else if (algorithm.RequiresCollectedResetKey)
                    {
                        values[i] = FinishSegment(
                            SequenceAlgorithm.FormatCounter(seqOpts[i]!, seqFirst[i] + n),
                            detail,
                            ruleCode);
                    }
                    result.Append(values[i]);
                }
                codes[n] = result.ToString();
            }

            return codes;
        }

        private string FinishSegment(string raw, CachedCodeRuleDetail detail, string ruleCode)
            => CodeSegmentTransforms.Apply(raw, detail.Transforms, _transforms, ruleCode);

        private ICodeRuleAlgorithm RequireAlgorithm(string ruleCode, CachedCodeRuleDetail detail, int index)
            => CodeRuleAlgorithms.Find(_algorithms, detail.AlgorithmClassName)
                ?? throw new InvalidRequestException(
                    $"编码规则【{ruleCode}】第 {index + 1} 段的算法「{detail.AlgorithmClassName}」不存在，可能所在模块未加载或已改名，请重新选择编码段。");

        private async Task<CachedCodeRule?> GetCachedRuleAsync(string ruleCode)
        {
            var key = CacheKeyPrefix + ruleCode;
            if (_cache.TryGetValue(key, out CachedCodeRule? hit) && hit != null)
                return hit;

            var rule = await _db.Queryable<global::ACL.SharedEntities.CodeRule>()
                .FirstAsync(r => r.Code == ruleCode);
            if (rule == null) return null;

            var details = await _db.Queryable<global::ACL.SharedEntities.CodeRuleDetail>()
                .Where(d => d.CodeRuleId == rule.Id)
                .OrderBy(d => d.SortOrder)
                .ToListAsync();

            var cachedDetails = (details ?? new List<global::ACL.SharedEntities.CodeRuleDetail>())
                .Select(d =>
                {
                    var algo = CodeRuleAlgorithms.Find(_algorithms, d.AlgorithmClassName);
                    return new CachedCodeRuleDetail
                    {
                        AlgorithmClassName = d.AlgorithmClassName ?? "",
                        SortOrder = d.SortOrder,
                        Parameters = d.Parameters ?? "",
                        Transforms = d.Transforms ?? "",
                        ParsedOptions = ParseOptions(algo, d.Parameters)
                    };
                })
                .ToList();

            var cached = new CachedCodeRule
            {
                Id = rule.Id,
                Code = rule.Code ?? ruleCode,
                Details = cachedDetails
            };

            _cache.Set(key, cached, CacheTtl);
            return cached;
        }

        internal static object? ParseOptions(ICodeRuleAlgorithm? algorithm, string? parameters)
        {
            if (algorithm == null) return null;
            return algorithm.SegmentKind switch
            {
                CodeRuleSegmentKind.Constant => FixedTextOptions.Parse(parameters),
                CodeRuleSegmentKind.Date => TimeOptions.Parse(parameters),
                CodeRuleSegmentKind.Sequence => SequenceOptions.Parse(parameters),
                _ => null
            };
        }

    }
}
