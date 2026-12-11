using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Runtime.Extensions;
using ACLPlugins.Runtime.Services;
using ACLPlugins.Runtime.Services.Shell;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.PluginLoad.Tests;

public class MvcPipelineRemovalTests
{
    [Fact]
    public void AddAclRuntime_DoesNotRegisterDeadMvcControllerInfrastructure()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SecretKey"] = "UnitTestJwtSecretKey_AtLeast32Bytes_2026!",
                ["IdGenerator:WorkerId"] = "0",
                ["AclRuntime:EnableWatcher"] = "false",
                ["ConnectionConfigs:0:ConfigId"] = "DefaultConnection",
                ["ConnectionConfigs:0:DbType"] = "Sqlite",
                ["ConnectionConfigs:0:ConnectionString"] = "DataSource=:memory:"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddAclRuntime(config);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true
        });

        Assert.Null(provider.GetService<IControllerActivator>());
        Assert.Null(provider.GetService<IActionDescriptorChangeProvider>());
        Assert.Null(provider.GetService<IActionDescriptorCollectionProvider>());

        Assert.NotNull(provider.GetService<IShellHost>());
        Assert.NotNull(provider.GetService<PluginManager>());
        Assert.NotNull(provider.GetService<RazorComponentEndpointRefresher>());
        Assert.NotNull(provider.GetService<IServiceRouter>());
        Assert.NotNull(provider.GetService<IServiceExecutor>());
    }

    [Fact]
    public void PluginManager_DoesNotDependOnMvcActionDescriptorProviders()
    {
        var ctorParams = typeof(PluginManager)
            .GetConstructors()
            .SelectMany(c => c.GetParameters())
            .Select(p => p.ParameterType.FullName ?? string.Empty)
            .ToList();

        Assert.DoesNotContain(ctorParams, name => name.StartsWith("Microsoft.AspNetCore.Mvc", StringComparison.Ordinal));
    }
}
