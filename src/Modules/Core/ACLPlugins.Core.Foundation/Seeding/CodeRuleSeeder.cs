using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.Seeding
{
    /// <summary>
    /// 启动时若常用编码规则缺失则自动播种，确保 QMS_NCR_RULE 等开箱即用。
    /// </summary>
    public static class CodeRuleSeeder
    {
        public static async Task SeedIfEmptyAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var sp = scope.ServiceProvider;
            var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("Foundation.CodeRuleSeeder");

            var ruleRepo = sp.GetRequiredService<IRepository<global::ACL.SharedEntities.CodeRule>>();
            var detailRepo = sp.GetRequiredService<IRepository<CodeRuleDetail>>();

            var db = sp.GetRequiredService<ISqlSugarClient>();
            bool exists;
            using (ACLPlugins.Security.DataAuthContext.LoadAll("启动种子：判断默认编码规则是否存在（含软删行）"))
                exists = await db.Queryable<global::ACL.SharedEntities.CodeRule>().ClearFilter<ISoftDelete>()
                    .AnyAsync(r => r.Code == "QMS_NCR_RULE");
            if (!exists)
            {
                var ncrRule = new global::ACL.SharedEntities.CodeRule
                {
                    Id = SnowFlakeSingle.Instance.NextId(),
                    Code = "QMS_NCR_RULE",
                    Name = "不合格审核单号编码规则",
                    Type = "Common",
                    Description = "系统默认不合格审核单编码规则 (NCR-yyyyMMdd-XXXX)"
                };

                var details = new List<CodeRuleDetail>
                {
                    new CodeRuleDetail
                    {
                        Id = SnowFlakeSingle.Instance.NextId(),
                        CodeRuleId = ncrRule.Id,
                        SortOrder = 1,
                        AlgorithmClassName = typeof(FixedTextAlgorithm).FullName!,
                        Parameters = "{\"Text\":\"NCR-\"}"
                    },
                    new CodeRuleDetail
                    {
                        Id = SnowFlakeSingle.Instance.NextId(),
                        CodeRuleId = ncrRule.Id,
                        SortOrder = 2,
                        AlgorithmClassName = typeof(TimeAlgorithm).FullName!,
                        Parameters = "{\"Format\":\"yyyyMMdd\"}"
                    },
                    new CodeRuleDetail
                    {
                        Id = SnowFlakeSingle.Instance.NextId(),
                        CodeRuleId = ncrRule.Id,
                        SortOrder = 3,
                        AlgorithmClassName = typeof(FixedTextAlgorithm).FullName!,
                        Parameters = "{\"Text\":\"-\"}"
                    },
                    new CodeRuleDetail
                    {
                        Id = SnowFlakeSingle.Instance.NextId(),
                        CodeRuleId = ncrRule.Id,
                        SortOrder = 4,
                        AlgorithmClassName = typeof(SequenceAlgorithm).FullName!,
                        Parameters = "{\"Length\":4,\"ResetPolicy\":\"Daily\",\"StartValue\":1,\"Step\":1}"
                    }
                };
                await sp.GetRequiredService<IUnitOfWorkManager>().ExecuteTransactionAsync(async () =>
                {
                    await Seeding.SeedTable.WriteAsync<global::ACL.SharedEntities.CodeRule>(db, () => ruleRepo.InsertAsync(ncrRule));
                    await Seeding.SeedTable.WriteAsync<CodeRuleDetail>(db, () => detailRepo.InsertManyAsync(details));
                }, typeof(global::ACL.SharedEntities.CodeRule), typeof(CodeRuleDetail));
                logger?.LogInformation("Seeded default QMS_NCR_RULE with 4 segments.");
            }
        }
    }
}
