using System;
using System.Threading.Tasks;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations.Pipeline;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.CodeRule.Services
{
    /// <summary>编码规则或编码段写完后，失效对应规则的缓存。</summary>
    public sealed class CodeRuleCacheObserver : IEntitySavedObserver
    {
        public bool Accepts(Type entityType)
            => entityType == typeof(ACL.SharedEntities.CodeRule) || entityType == typeof(ACL.SharedEntities.CodeRuleDetail);

        public async Task OnSavedAsync(object entity, DataAction action, IServiceProvider services)
        {
            var svc = services.GetService<CodeRuleService>();
            if (svc == null) return;
            switch (entity)
            {
                case ACL.SharedEntities.CodeRule rule:
                    svc.InvalidateCache(rule.Code);
                    break;
                case ACL.SharedEntities.CodeRuleDetail detail:
                    await svc.InvalidateCacheByRuleIdAsync(detail.CodeRuleId);
                    break;
            }
        }
    }
}
