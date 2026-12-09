using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Abstractions
{
    /// <summary>
    /// 跨模块事件处理器接口。
    /// 任何想要监听某类事件的插件，只需在其自己的 DI 容器中
    /// 注册实现了此接口的类即可，无需和发布方产生任何项目引用。
    /// </summary>
    /// <typeparam name="TEvent">要监听的事件类型</typeparam>
    public interface IEventHandler<TEvent> where TEvent : IEvent
    {
        Task HandleAsync(TEvent @event, CancellationToken cancellationToken = default);
    }
}
