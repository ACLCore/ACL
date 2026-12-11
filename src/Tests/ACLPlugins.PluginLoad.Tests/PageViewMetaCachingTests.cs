using System.Globalization;
using ACLPlugins.Abstractions;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.PluginLoad.Tests;

public class PageViewMetaCachingTests
{
    private sealed class CachingProbeItem : ManagedEntity
    {
        public long Id { get; set; }
    }

    private sealed class CachingProbeEntity : ManagedEntity
    {
        public long Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public List<CachingProbeItem> Items { get; set; } = new();
    }

    private sealed class CountingProbePageView : PageView<CachingProbeEntity>
    {
        public int BuildCount { get; private set; }
        public IServiceProvider? LastSeenServices { get; private set; }

        protected override void OnGlobal()
        {
            BuildCount++;
            LastSeenServices = ServiceProvider;
            View.BindProperty(x => x.Code).Header("编码");
            View.BindChildProperty(x => x.Items).Header("明细");
            View.Layout(root => root
                .Row("*", tabs => tabs
                    .AsTabs()
                    .Child(x => x.Items)
                    .ContributedParts()));
        }
    }

    private sealed class ProbePartContributor : IEntityPagePartContributor
    {
        public IEnumerable<EntityPagePartContribution> GetContributions()
        {
            yield return new EntityPagePartContribution
            {
                HostEntityName = nameof(CachingProbeEntity),
                ViewCode = "ProbeExtensionPart",
                Title = "扩展页签",
                BindField = "Id",
                Order = 10
            };
        }
    }

    [Fact]
    public void ViewMeta_CachesWithinSameInstanceContext_AndInvalidatesWhenServicesOrCultureChange()
    {
        var previousAmbient = AppServices.Current;
        var previousCulture = CultureInfo.CurrentUICulture;
        try
        {
            AppServices.Current = null;
            CultureInfo.CurrentUICulture = new CultureInfo("zh-CN");

            var pageView = new CountingProbePageView();

            // 模拟 DataQueryExecutor 单次分页查询连续 5 次读取同一实例的 ViewMeta
            var first = pageView.ViewMeta;
            var second = pageView.ViewMeta;
            var third = pageView.ViewMeta;
            var fourth = pageView.ViewMeta;
            var fifth = pageView.ViewMeta;

            Assert.Equal(1, pageView.BuildCount);
            Assert.Same(first, second);
            Assert.Same(first, fifth);
            Assert.Single(first.Layout!.Nodes[0].Nodes);

            // 注入带扩展页签贡献者的环境服务容器后，应自动失效并重建
            var servicesWithContributor = new ServiceCollection()
                .AddSingleton<IEntityPagePartContributor>(new ProbePartContributor())
                .BuildServiceProvider();
            AppServices.Current = servicesWithContributor;

            var withAmbient = pageView.ViewMeta;
            var withAmbientAgain = pageView.ViewMeta;

            Assert.Equal(2, pageView.BuildCount);
            Assert.Same(servicesWithContributor, pageView.LastSeenServices);
            Assert.Same(withAmbient, withAmbientAgain);
            Assert.Equal(2, withAmbient.Layout!.Nodes[0].Nodes.Count);

            // 显式 AttachServices 切换到新容器时也应失效重建
            var explicitServices = new ServiceCollection().BuildServiceProvider();
            AppServices.Current = null;
            pageView.AttachServices(explicitServices);

            var withExplicit = pageView.ViewMeta;
            Assert.Equal(3, pageView.BuildCount);
            Assert.Same(explicitServices, pageView.LastSeenServices);
            Assert.Single(withExplicit.Layout!.Nodes[0].Nodes);

            // UI 语言切换时，同一实例也应重新构建并应用新语言本地化
            CultureInfo.CurrentUICulture = new CultureInfo("en-US");
            var enMeta = pageView.ViewMeta;
            var enMetaAgain = pageView.ViewMeta;

            Assert.Equal(4, pageView.BuildCount);
            Assert.NotSame(withExplicit, enMeta);
            Assert.Same(enMeta, enMetaAgain);
        }
        finally
        {
            AppServices.Current = previousAmbient;
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }
}
