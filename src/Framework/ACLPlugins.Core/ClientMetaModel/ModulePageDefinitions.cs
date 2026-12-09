using System.Reflection;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.UI.Definition.ClientMetaModel;

public sealed record ModulePageAssembly(Assembly Assembly);

/// <summary>本代活动模块的页面定义。扫描目录和命令依赖读取同一份元数据。</summary>
public sealed class ModulePageDefinitions(IEnumerable<ModulePageAssembly> modules, IServiceProvider services)
{
    private readonly Lazy<IReadOnlyDictionary<Assembly, IReadOnlyList<EntityViewMeta>>> _views = new(() =>
        modules.Select(x => x.Assembly).Distinct().ToDictionary(a => a, a => Build(a, services)));

    public IReadOnlyList<EntityViewMeta>? GetViews(Assembly assembly)
        => _views.Value.GetValueOrDefault(assembly);
    public IEnumerable<EntityViewMeta> GetAll() => _views.Value.Values.SelectMany(x => x);

    private static IReadOnlyList<EntityViewMeta> Build(Assembly assembly, IServiceProvider services)
    {
        using var _ = ACLPlugins.Abstractions.Localization.UiText.UseCulture(ACLPlugins.Abstractions.Localization.UiText.DefaultCulture);
        var result = new List<EntityViewMeta>();
        foreach (var type in assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters))
        {
            var method = type.GetMethod("Build", Type.EmptyTypes);
            if (method?.ReturnType != typeof(EntityViewMeta)) continue;
            try
            {
                var instance = Activator.CreateInstance(type);
                if (instance is IPageViewServiceAware aware) aware.AttachServices(services);
                result.Add((EntityViewMeta)method.Invoke(instance, null)!);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"无法构建模块页面定义：{type.FullName}", ex);
            }
        }
        return result;
    }
}

