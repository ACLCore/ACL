using System;
using System.Collections.Generic;
using System.Linq;
using ACL.SharedEntities.PageConfig;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.PageConfig;
using ACLPlugins.Data.Operations.Services;
using ACLPlugins.Security;
using PageConfigEntity = ACL.SharedEntities.PageConfig.PageConfig;

namespace ACLPlugins.Core.Foundation.PageConfig.Services
{
    /// <summary>
    /// 页面配置汇总：代码里的声明盖上已保存的值。没保存过的项用默认值，没声明过的库行不出现。
    /// </summary>
    public static class PageConfigSummary
    {
        public static List<PageConfigEntity> Compose(
            IReadOnlyList<PageConfigDefinition> definitions,
            IReadOnlyList<PageConfigEntity> saved,
            string? orgId)
        {
            var org = OrgScope.OrGlobal(orgId);
            var rows = new List<PageConfigEntity>();
            using (ManagedEntity.SuspendTracking())
            {
                foreach (var def in definitions
                    .OrderBy(d => d.PageCode, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.ConfigKey, StringComparer.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(def.PageCode) || string.IsNullOrWhiteSpace(def.ConfigKey))
                        continue;
                    var source = Pick(saved, def.PageCode, def.ConfigKey, org);
                    rows.Add(new PageConfigEntity
                    {
                        Id = source?.Id ?? SyntheticId(def.PageCode, def.ConfigKey),
                        OrgId = source?.OrgId ?? OrgScope.Global,
                        EnterpriseId = source?.EnterpriseId ?? OrgScope.Global,
                        PageCode = def.PageCode,
                        ConfigKey = def.ConfigKey,
                        ConfigName = DisplayName(def),
                        ConfigType = def.ConfigType ?? string.Empty,
                        ConfigValue = CurrentValue(source, def),
                        DefaultValueText = def.DefaultValue,
                        Description = def.Description,
                        IsActive = source?.IsActive ?? true,
                        CreatedAt = source?.CreatedAt ?? default,
                        CreatedBy = source?.CreatedBy,
                        UpdatedAt = source?.UpdatedAt ?? default,
                        UpdatedBy = source?.UpdatedBy
                    });
                }
            }
            return rows;
        }

        public static List<PageConfigEntity> Filter(IReadOnlyList<PageConfigEntity> rows, string? filter)
            => FilterParser.Filter(rows, filter);

        public static string DisplayName(PageConfigDefinition def)
            => string.IsNullOrWhiteSpace(def.ConfigName) ? def.ConfigKey : def.ConfigName;

        public static string? CurrentValue(PageConfigEntity? saved, PageConfigDefinition def)
            => saved != null ? saved.ConfigValue : def.DefaultValue;

        /// <summary>同一配置项优先指定组织的保存值，没有再用全局行。没声明的键不会被选中。</summary>
        public static PageConfigEntity? Pick(IReadOnlyList<PageConfigEntity> saved, string pageCode, string configKey, string org)
        {
            PageConfigEntity? global = null;
            foreach (var row in saved)
            {
                if (!string.Equals(row.PageCode, pageCode, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(row.ConfigKey, configKey, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(OrgScope.OrGlobal(row.OrgId), org, StringComparison.OrdinalIgnoreCase))
                    return row;
                if (string.Equals(OrgScope.OrGlobal(row.OrgId), OrgScope.Global, StringComparison.OrdinalIgnoreCase))
                    global = row;
            }
            return global;
        }

        private static long SyntheticId(string pageCode, string configKey)
        {
            unchecked
            {
                long hash = 1469598103934665603L;
                foreach (var ch in (pageCode + "\n" + configKey).ToUpperInvariant())
                    hash = (hash ^ ch) * 1099511628211L;
                if (hash == 0) return -1;
                return hash > 0 ? -hash : hash;
            }
        }
    }
}
