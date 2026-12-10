using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using ACLPlugins.Security;

namespace ACLPlugins.Runtime.Endpoints;

public sealed record EntityReadAccessDecision(
    IReadOnlyList<string> SkipEagerLoad,
    IReadOnlyList<string> DeniedChildEntities);

/// <summary>
/// 检查列表查询和导出时，当前用户是否有关联表与子表的查看权限：
/// 1. 请求里显式指定的 includes 无权查看 → 抛出 <see cref="ForbiddenException"/>；
/// 2. 视图自动加载的关联属性无权查看 → 跳过该关联，不拒绝主表；
/// 3. 子表无权查看 → 返回子表实体名，序列化时置空。
/// </summary>
public sealed class EntityReadAccessPolicy
{
    private readonly Func<string, IEnumerable<string>?, string?, IEnumerable<string>> _getIncludedEntities;
    private readonly Func<string, string?, IEnumerable<string>> _getViewEagerLoadProperties;
    private readonly Func<string, IEnumerable<string>> _getReachableChildEntities;
    private readonly Func<string, bool> _isRegisteredEntity;
    private readonly Func<string, Task<bool>> _hasPermission;

    public EntityReadAccessPolicy(
        Func<string, IEnumerable<string>?, string?, IEnumerable<string>> getIncludedEntities,
        Func<string, string?, IEnumerable<string>> getViewEagerLoadProperties,
        Func<string, IEnumerable<string>> getReachableChildEntities,
        Func<string, bool> isRegisteredEntity,
        Func<string, Task<bool>> hasPermission)
    {
        _getIncludedEntities = getIncludedEntities;
        _getViewEagerLoadProperties = getViewEagerLoadProperties;
        _getReachableChildEntities = getReachableChildEntities;
        _isRegisteredEntity = isRegisteredEntity;
        _hasPermission = hasPermission;
    }

    public static EntityReadAccessPolicy For(DataOperations data, Func<string, Task<bool>> hasPermission)
        => new(
            (entity, includes, viewCode) => data.GetIncludedEntityNames(entity, includes, viewCode, includeViewEagerLoad: false),
            (entity, viewCode) => data.GetViewEagerLoadProperties(entity, viewCode),
            entity => data.GetReachableChildEntityNames(entity),
            EntityRegistry.ContainsEntity,
            hasPermission);

    public async Task<EntityReadAccessDecision> ResolveAsync(string entity, IEnumerable<string>? includes, string? viewCode)
    {
        foreach (var related in _getIncludedEntities(entity, includes, viewCode))
        {
            if (string.Equals(related, entity, StringComparison.OrdinalIgnoreCase)) continue;
            var code = EntityPermission.For(related, "View");
            if (!await _hasPermission(code))
                throw ForbiddenException.NoPermission(code, related);
        }

        var skipEagerLoad = new List<string>();
        foreach (var path in _getViewEagerLoadProperties(entity, viewCode))
        {
            foreach (var related in _getIncludedEntities(entity, new[] { path }, viewCode))
            {
                if (string.Equals(related, entity, StringComparison.OrdinalIgnoreCase)) continue;
                if (!await _hasPermission(EntityPermission.For(related, "View")))
                {
                    skipEagerLoad.Add(path.Split('.')[0].Trim());
                    break;
                }
            }
        }

        var deniedChildren = new List<string>();
        foreach (var related in _getReachableChildEntities(entity))
        {
            if (string.Equals(related, entity, StringComparison.OrdinalIgnoreCase)) continue;
            if (!_isRegisteredEntity(related)) continue;
            if (!await _hasPermission(EntityPermission.For(related, "View")))
                deniedChildren.Add(related);
        }

        return new EntityReadAccessDecision(skipEagerLoad, deniedChildren);
    }
}
