using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Data.Operations.Pipeline
{
    /// <summary>
    /// 持久化成功后依次调用已注册的 <see cref="IEntitySavedObserver"/>。
    /// 观察者抛错会回滚当前保存事务。
    /// </summary>
    internal sealed class EntitySavedObserverMiddleware : ISaveMiddleware
    {
        public static readonly EntitySavedObserverMiddleware Instance = new();

        public async Task InvokeAsync(SaveContext context, SaveDelegate next)
        {
            await next(context);

            IEnumerable<IEntitySavedObserver> observers;
            try
            {
                observers = context.ServiceProvider.GetServices<IEntitySavedObserver>();
            }
            catch
            {
                return;
            }

            foreach (var observer in observers)
            {
                if (!observer.Accepts(context.EntityType))
                    continue;
                await observer.OnSavedAsync(context.Entity, context.Action, context.ServiceProvider);
            }
        }
    }
}
