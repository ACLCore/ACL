using System.Threading.Tasks;

namespace ACLPlugins.Data.Operations.Pipeline
{
    /// <summary>
    /// 保存管道委托。代表管道中的"下一步"操作。
    /// </summary>
    public delegate Task SaveDelegate(SaveContext context);

    /// <summary>
    /// 保存管道中间件接口，采用洋葱模型向保存流程注入横切逻辑（如审计、缓存刷新、编码生成）。
    /// </summary>
    public interface ISaveMiddleware
    {
        /// <summary>
        /// 执行中间件逻辑。
        /// 必须调用 <paramref name="next"/> 以继续管道，否则后续中间件和持久化将被跳过。
        /// </summary>
        /// <param name="context">保存上下文，包含实体、动作类型、服务提供者等信息。</param>
        /// <param name="next">管道中的下一步委托。</param>
        Task InvokeAsync(SaveContext context, SaveDelegate next);
    }
}
