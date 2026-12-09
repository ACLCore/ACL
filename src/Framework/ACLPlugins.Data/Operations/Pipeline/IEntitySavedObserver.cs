using System;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;

namespace ACLPlugins.Data.Operations.Pipeline
{
    /// <summary>
    /// 任意实体保存成功后回调（事务内、写入之后）。
    /// 只处理删除等必须跟着走的事；不要在主数据每次保存时给业务表插空行。
    /// 在插件 <c>ConfigureServices</c> 中 <c>AddScoped&lt;IEntitySavedObserver, T&gt;()</c>。
    /// </summary>
    public interface IEntitySavedObserver
    {
        bool Accepts(Type entityType);

        Task OnSavedAsync(object entity, DataAction action, IServiceProvider services);
    }
}
