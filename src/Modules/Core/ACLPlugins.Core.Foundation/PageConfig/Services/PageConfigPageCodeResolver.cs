using System;
using ACLPlugins.Core.PageConfig;
using ACLPlugins.Data;

namespace ACLPlugins.Core.Foundation.PageConfig.Services
{
    /// <summary>
    /// 把前端传来的 pageCode / 实体名收到 Registry 里的 PageCode。
    /// </summary>
    public static class PageConfigPageCodeResolver
    {
        public static string Resolve(string? payloadPageCode, string? entityName)
        {
            var incoming = FirstNonEmpty(payloadPageCode, entityName);
            if (string.IsNullOrWhiteSpace(incoming))
                return string.Empty;

            if (PageConfigRegistry.GetDefinitions(incoming).Count > 0)
                return incoming;

            var type = EntityRegistry.GetEntityType(incoming)
                ?? EntityRegistry.GetEntityType(entityName ?? string.Empty);
            if (type != null)
            {
                var mapped = PageConfigRegistry.GetPageCodeByType(type);
                if (!string.IsNullOrWhiteSpace(mapped))
                    return mapped;
            }

            return incoming;
        }

        private static string? FirstNonEmpty(params string?[] values)
            => Array.Find(values, v => !string.IsNullOrWhiteSpace(v));
    }
}
