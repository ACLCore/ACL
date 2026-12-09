using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ACLPlugins.Commands;

/// <summary>
/// 「从目录多选并向子表追加关系行」命令的公共骨架，统一处理父行校验、去重、写入及结果汇总。
/// 子类须实现 <see cref="RejectAsync"/> 做越权校验，并应批量查库避免逐条查询。
/// </summary>
/// <typeparam name="TRequest">命令入参</typeparam>
/// <typeparam name="TKey">目标行的键，一般是 <c>long</c> Id，也可以是编码这类字符串</typeparam>
public abstract class LinkAppendHandler<TRequest, TKey> : ViewCommandHandler<TRequest, object>
    where TRequest : class
    where TKey : notnull
{
    /// <summary>提示里的量词，如「人」「个角色」。</summary>
    protected abstract string Unit { get; }

    /// <summary>没选父行时的提示，如「请先选择用户」。</summary>
    protected abstract string ParentPrompt { get; }

    /// <summary>没选目标时的提示，如「请先选择角色」。</summary>
    protected abstract string TargetPrompt { get; }

    /// <summary>目标查不到时的拒绝原因，如「角色不存在」。</summary>
    protected virtual string MissingReason => "不存在";

    /// <summary>子表里已经有这一条时的拒绝原因，如「已拥有该角色」。</summary>
    protected virtual string ExistsReason => "已存在";

    /// <summary>键的比较方式。编码类键需要忽略大小写时覆盖它。</summary>
    protected virtual IEqualityComparer<TKey>? KeyComparer => null;

    protected abstract long ParentIdOf(TRequest data);

    protected abstract IReadOnlyList<TKey> KeysOf(TRequest data);

    /// <summary>一次查出全部目标行。返回里没有的键按 <see cref="MissingReason"/> 拒绝。</summary>
    protected abstract Task<IReadOnlyDictionary<TKey, LinkAppendItem>> LoadTargetsAsync(IReadOnlyList<TKey> keys);

    /// <summary>子表里已经存在的键，按 <see cref="ExistsReason"/> 拒绝。</summary>
    protected abstract Task<IReadOnlyCollection<TKey>> LoadExistingAsync(long parentId);

    /// <summary>逐条判断还能不能加：返回 键 → 拒绝原因，没返回的放行。权限校验写在这里。</summary>
    protected abstract Task<IReadOnlyDictionary<TKey, ACLPlugins.Abstractions.Routing.ClientReason>> RejectAsync(long parentId, IReadOnlyList<TKey> candidates);

    /// <summary>在一个事务里写入通过的行。</summary>
    protected abstract Task InsertAsync(long parentId, IReadOnlyList<TKey> keys);

    /// <summary>写入之后：失效权限缓存、写审计、踢下线。</summary>
    protected virtual Task OnAppendedAsync(long parentId, IReadOnlyList<TKey> keys) => Task.CompletedTask;

    protected static ACLPlugins.Abstractions.Routing.ClientReason MapReason(ACLPlugins.Abstractions.Routing.IClientErrorMapper mapper, System.Exception ex, string exit)
        => ACLPlugins.Abstractions.Routing.ClientReasonExtensions.ReasonFor(mapper, ex, null, exit);

    protected virtual string DisplayOf(TKey key) => key.ToString() ?? string.Empty;

    protected sealed override async Task<object?> ExecuteCoreAsync(TRequest? data, ViewCommandArgs args)
    {
        if (data == null) return CommandResult.Fail(ParentPrompt);

        var parentId = ParentIdOf(data);
        if (parentId <= 0) return CommandResult.Fail(ParentPrompt);

        var keys = Normalize(KeysOf(data));
        if (keys.Count == 0) return CommandResult.Fail(TargetPrompt);

        var result = new LinkAppendResult();
        var targets = await LoadTargetsAsync(keys);
        var existing = ToSet(await LoadExistingAsync(parentId));

        var candidates = new List<TKey>();
        foreach (var key in keys)
        {
            if (!targets.TryGetValue(key, out var target))
            {
                result.Rejected.Add(LinkAppendIssue.Of(DisplayOf(key), ACLPlugins.Abstractions.Routing.ClientReason.NotFound(MissingReason)));
            }
            else if (existing.Contains(key))
            {
                result.Rejected.Add(LinkAppendIssue.Of(target.Code, ACLPlugins.Abstractions.Routing.ClientReason.Duplicate(ExistsReason)));
            }
            else
            {
                candidates.Add(key);
            }
        }

        if (candidates.Count > 0)
        {
            var refused = await RejectAsync(parentId, candidates);
            var accepted = new List<TKey>();
            foreach (var key in candidates)
            {
                if (refused.TryGetValue(key, out var reason) && !string.IsNullOrWhiteSpace(reason?.Message))
                    result.Rejected.Add(LinkAppendIssue.Of(targets[key].Code, reason));
                else
                    accepted.Add(key);
            }

            if (accepted.Count > 0)
            {
                await InsertAsync(parentId, accepted);
                await OnAppendedAsync(parentId, accepted);
                result.Added.AddRange(accepted.Select(key => targets[key]));
            }
        }

        return result.ToCommandResult(Unit);
    }

    /// <summary>去掉空键并按 <see cref="KeyComparer"/> 去重，保持前端传来的顺序。</summary>
    private List<TKey> Normalize(IReadOnlyList<TKey>? keys)
    {
        if (keys == null) return new List<TKey>();
        var seen = ToSet(System.Array.Empty<TKey>());
        var result = new List<TKey>();
        foreach (var key in keys)
        {
            if (key == null || IsBlank(key) || !seen.Add(key)) continue;
            result.Add(key);
        }
        return result;
    }

    private HashSet<TKey> ToSet(IReadOnlyCollection<TKey> keys) => new(keys, KeyComparer);

    private static bool IsBlank(TKey key) => key switch
    {
        long id => id <= 0,
        int id => id <= 0,
        string text => string.IsNullOrWhiteSpace(text),
        _ => false
    };
}
