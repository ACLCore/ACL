using ACLPlugins.Core.Framework;
using System;
using System.Threading.Tasks;

namespace ACLPlugins.Data.Operations.Pipeline
{
    /// <summary>
    /// 只处理某一个实体的保存中间件。插件按实体登记保存前校验，框架不需要知道具体业务。
    /// 单条保存、批量、删除、导入、子表写入都会走到这里。
    /// </summary>
    public abstract class EntitySaveMiddleware<T> : ISaveMiddleware where T : class
    {
        public async Task InvokeAsync(SaveContext context, SaveDelegate next)
        {
            if (context.Entity is T entity)
                await OnSavingAsync(entity, context.Original as T, context.Action, context.ServiceProvider);
            await next(context);
        }

        /// <summary>保存前校验；抛异常即拒绝本次写入。<paramref name="original"/> 在新增时为 null。</summary>
        protected abstract Task OnSavingAsync(T entity, T? original, DataAction action, IServiceProvider sp);
    }
}
