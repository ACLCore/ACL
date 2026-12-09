using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;

namespace ACLPlugins.Commands;

/// <summary>
/// 面向实体列表批处理视图命令的抽象基类。
/// 规范了实体批处理逻辑，内置完整的 OnSaving -> ProcessEntities -> OnSaved 数据处理生命周期。
/// </summary>
/// <typeparam name="TEntity">托管业务实体类型</typeparam>
public abstract class EntityListCommandHandler<TEntity> : ViewCommandHandler<List<TEntity>, object>
    where TEntity : ManagedEntity
{
    protected override async Task<object?> ExecuteCoreAsync(List<TEntity>? entities, ViewCommandArgs args)
    {
        entities ??= new List<TEntity>();

        await OnSavingAsync(entities, args);
        var result = await ProcessEntitiesAsync(entities, args);
        await OnSavedAsync(entities, args);

        return result;
    }

    /// <summary>
    /// 实体保存/批处理前的业务规则校验与数据预处理钩子
    /// </summary>
    protected virtual Task OnSavingAsync(List<TEntity> entities, ViewCommandArgs args) => Task.CompletedTask;

    /// <summary>
    /// 核心实体批处理逻辑实现
    /// </summary>
    protected abstract Task<object?> ProcessEntitiesAsync(List<TEntity> entities, ViewCommandArgs args);

    /// <summary>
    /// 实体批处理完成后的后置逻辑与通知钩子
    /// </summary>
    protected virtual Task OnSavedAsync(List<TEntity> entities, ViewCommandArgs args) => Task.CompletedTask;
}
