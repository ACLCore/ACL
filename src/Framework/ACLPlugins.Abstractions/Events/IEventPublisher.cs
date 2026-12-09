using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Abstractions
{
    /// <summary>
    /// 跨模块事件发布者接口，将事件分发给所有已注册对应处理器（可无缝替换为分布式消息总线实现）。
    /// </summary>
    public interface IEventPublisher
    {
        Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
            where TEvent : IEvent;
    }
}
