using System.Text.Json;
using System.Text.Json.Serialization;
using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Core.CodeRule
{
    /// <summary>
    /// 编码规则算法上下文，在算法链路执行时传递给每个算法段。
    /// </summary>
    public class CodeRuleAlgorithmContext
    {
        private static readonly JsonSerializerOptions OptionsJson = new()
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };

        /// <summary>
        /// 本段的 JSON 配置参数（由用户在规则明细中填写）。
        /// 例如 FixedText: {"Text":"P-"}，Time: {"Format":"yyyyMMdd"}，Sequence: {"Length":4,"ResetPolicy":"Daily"}
        /// </summary>
        public string Parameters { get; set; } = "";

        /// <summary>
        /// 冷路径预解析后的强类型参数；热路径优先使用，避免反复 JSON Parse。
        /// </summary>
        public object? ParsedOptions { get; set; }

        /// <summary>
        /// 父规则的编码（如 "BM029"），用于序列号的隔离计数。
        /// </summary>
        public string RuleCode { get; set; } = "";

        /// <summary>
        /// 校验段专用：前面所有段的最终值（流水已是真号）。普通段拿到的是空串。
        /// </summary>
        public string AccumulatedResult { get; set; } = "";

        /// <summary>
        /// 序列号提供者，由宿主注入，保证并发安全。
        /// </summary>
        public ISequenceProvider? SequenceProvider { get; set; }

        /// <summary>
        /// 业务日期（可选），未指定时默认使用当前时间。
        /// </summary>
        public System.DateTime? BusinessDate { get; set; }

        /// <summary>
        /// 流水计数分堆键。未指定时由流水段按重置周期（天/月/年/不重置）从业务日期得出。
        /// </summary>
        public string ResetKey { get; set; } = "";

        /// <summary>
        /// 正在发号的业务单据（保存时由页面传入）。预览、或调用方没有单据时为 null。
        /// </summary>
        public object? Entity { get; set; }

        /// <summary>发号所属组织。</summary>
        public string? OrgId { get; set; }

        /// <summary>预览时为 true：不占流水，<see cref="Entity"/> 通常为空。</summary>
        public bool IsPreview { get; set; }

        /// <summary>把 <see cref="Parameters"/> 读成参数类，属性名与参数规格的 Key 对应，不区分大小写。</summary>
        public T GetOptions<T>() where T : new()
        {
            if (string.IsNullOrWhiteSpace(Parameters)) return new T();
            try
            {
                return JsonSerializer.Deserialize<T>(Parameters, OptionsJson) ?? new T();
            }
            catch (JsonException)
            {
                throw new InvalidRequestException($"编码规则【{RuleCode}】的编码段参数格式不正确，请重新设置参数。");
            }
        }
    }
}
