using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ACLPlugins.Data.Operations.Pipeline
{
    /// <summary>
    /// 保存管道构建器，将 <see cref="ISaveMiddleware"/> 按注册顺序组装为洋葱模型委托链并以持久化核心为终点。
    /// </summary>
    public static class SavePipeline
    {
        /// <summary>
        /// 将中间件列表和终端操作组装为完整的管道委托链。
        /// </summary>
        /// <param name="middlewares">注册的中间件列表（按注册顺序执行）。</param>
        /// <param name="terminal">管道终端：实际的持久化操作（含 PageView 钩子）。</param>
        /// <returns>组装好的管道入口委托。</returns>
        public static SaveDelegate Build(IEnumerable<ISaveMiddleware> middlewares, SaveDelegate terminal)
        {
            var pipeline = terminal;

            // 从尾部向头部逐层包装（洋葱模型：最先注册的中间件在最外层）
            foreach (var middleware in middlewares.Reverse())
            {
                var next = pipeline;
                pipeline = context => middleware.InvokeAsync(context, next);
            }

            return pipeline;
        }
    }
}
