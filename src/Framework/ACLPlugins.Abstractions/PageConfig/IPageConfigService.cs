using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Abstractions.PageConfig
{
    /// <summary>
    /// 页面业务配置运行时服务：开关判定、单号规则绑定与生成、泛型配置存取。
    /// 支持可选物理工厂 <paramref name="orgId"/>；未命中工厂配置时回退到全局默认（OrgId 为空）。
    /// 入参 <c>pageCode</c> / <c>configKey</c> 与 PageView <c>UsePageConfig</c> 声明对齐。
    /// </summary>
    public interface IPageConfigService
    {
        /// <summary>
        /// 快速判断布尔功能开关是否开启（热路径走内存缓存）。
        /// </summary>
        /// <param name="pageCode">页面标识（与 UsePageConfig 声明一致）。</param>
        Task<bool> IsEnabledAsync(
            string pageCode,
            string configKey,
            bool defaultValue = false,
            string? orgId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 获取页面关联的编码规则雪花 ID（ConfigValue 优先存稳定 RuleCode，亦可为规则 Id 字符串）。
        /// </summary>
        /// <param name="pageCode">页面标识（与 UsePageConfig 声明一致）。</param>
        Task<long?> GetNumberRuleIdAsync(
            string pageCode,
            string configKey = "OrderNoRule",
            string? orgId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 基于页面当前绑定的编码规则自动生成流水号（联动 <c>CodeRuleService</c>）。
        /// </summary>
        /// <param name="pageCode">页面标识（与 UsePageConfig 声明一致）。</param>
        Task<string> GenerateNoAsync(
            string pageCode,
            string configKey = "OrderNoRule",
            string? orgId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 保存时按单据发号：编码段能读到 <paramref name="entity"/> 的字段（如工单产线）。
        /// </summary>
        Task<string> GenerateNoForEntityAsync(
            object entity,
            string pageCode,
            string configKey = "OrderNoRule",
            string? orgId = null,
            CancellationToken cancellationToken = default)
            => GenerateNoAsync(pageCode, configKey, orgId, cancellationToken);

        /// <summary>
        /// 获取泛型配置值（ConfigValue JSON 反序列化为 POCO；标量字符串亦可包装）。
        /// </summary>
        /// <param name="pageCode">页面标识（与 UsePageConfig 声明一致）。</param>
        Task<TValue?> GetConfigAsync<TValue>(
            string pageCode,
            string configKey,
            string? orgId = null,
            CancellationToken cancellationToken = default)
            where TValue : class, new();

        /// <summary>
        /// 读取标量配置原文（文本/数字项）。优先 ConfigValue，其次库内 DefaultValue，
        /// 再次 Registry 声明默认值，最后回退 <paramref name="defaultValue"/>。
        /// </summary>
        Task<string?> GetValueAsync(
            string pageCode,
            string configKey,
            string? defaultValue = null,
            string? orgId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 更新（或插入）页面配置项；保存后主动驱逐本地缓存，即时生效。
        /// 写入按精确 orgId 命中，不回退全局。
        /// </summary>
        /// <param name="pageCode">页面标识（与 UsePageConfig 声明一致）。</param>
        Task SaveConfigAsync(
            string pageCode,
            string configKey,
            string configValue,
            string? operatorUser = null,
            string? orgId = null,
            CancellationToken cancellationToken = default);
    }
}
