using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Content.Settings;
using ACLPlugins.Runtime.Services.Shell;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Localization;

public sealed class SiteDefaultCultureProvider : RequestCultureProvider
{
    private readonly Func<HttpContext, ISiteSettingsService?>? _settingsAccessor;

    public SiteDefaultCultureProvider(Func<HttpContext, ISiteSettingsService?>? settingsAccessor = null)
    {
        _settingsAccessor = settingsAccessor;
    }

    public override async Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        if (httpContext == null) return null;

        IServiceScope? fallbackScope = null;
        try
        {
            var settings = _settingsAccessor?.Invoke(httpContext)
                           ?? httpContext.RequestServices?.GetService<ISiteSettingsService>();
            if (settings == null)
            {
                var shellRoot = httpContext.RequestServices?.GetService<IShellHost>()?.ActiveShell?.ServiceProvider;
                if (shellRoot != null)
                {
                    // ActiveShell 根容器不能直接解析 Scoped 服务，必须创建独立作用域用完即释放
                    fallbackScope = shellRoot.CreateScope();
                    settings = fallbackScope.ServiceProvider.GetService<ISiteSettingsService>();
                }
            }

            if (settings == null) return null;

            var section = await settings.GetSectionAsync("GeneralSiteSettings");
            if (section == null) return null;

            string? lang = null;
            if (section.TryGetPropertyValue("DefaultLanguage", out var node) && node != null)
            {
                if (node is JsonValue val && val.TryGetValue<string>(out var s))
                {
                    lang = s;
                }
                else if (node is JsonObject obj &&
                         obj.TryGetPropertyValue("Text", out var textNode) &&
                         textNode is JsonValue textVal &&
                         textVal.TryGetValue<string>(out var ts))
                {
                    lang = ts;
                }
            }

            if (string.IsNullOrWhiteSpace(lang)) return null;
            var trimmed = lang.Trim();
            if (!UiText.SupportedCultures.Any(c => string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase)))
                return null;

            return new ProviderCultureResult(UiText.DefaultCulture, trimmed);
        }
        catch
        {
            return null;
        }
        finally
        {
            fallbackScope?.Dispose();
        }
    }
}
