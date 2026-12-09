using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.PageConfig;

namespace ACLPlugins.Core.PageConfig
{
    /// <summary>
    /// 按 PageView 声明回填单号。只认 Registry 里 RegisterNumberRule 写下的 TargetProperty。
    /// </summary>
    public static class PageConfigCoreFill
    {
        public static async Task<bool> TryFillBillNoAsync(
            IPageConfigService service,
            object entity,
            string? orgId = null,
            bool replaceExisting = false,
            CancellationToken cancellationToken = default)
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            if (entity == null) return false;

            var type = entity.GetType();
            var pageCode = PageConfigRegistry.GetPageCodeByType(type);
            if (string.IsNullOrWhiteSpace(pageCode))
                return false;

            var def = PageConfigRegistry.GetDefinitions(pageCode)
                .FirstOrDefault(d => string.Equals(d.ConfigType,
                    PageConfigConstants.TypeNumberRule, StringComparison.OrdinalIgnoreCase));
            if (def == null || string.IsNullOrWhiteSpace(def.TargetProperty))
                return false;

            var prop = type.GetProperty(def.TargetProperty);
            if (prop?.PropertyType != typeof(string) || !prop.CanWrite)
                return false;

            var existing = prop.GetValue(entity) as string;
            if (!replaceExisting && !string.IsNullOrWhiteSpace(existing))
                return false;

            orgId ??= type.GetProperty("OrgId")?.GetValue(entity) as string;
            var no = await service.GenerateNoForEntityAsync(entity, pageCode, def.ConfigKey, orgId, cancellationToken);
            if (string.IsNullOrWhiteSpace(no))
                return false;

            prop.SetValue(entity, no);
            return true;
        }
    }
}
