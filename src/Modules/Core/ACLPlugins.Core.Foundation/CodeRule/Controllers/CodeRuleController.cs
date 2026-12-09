using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.CodeRule;
using ACLPlugins.Core.Foundation.CodeRule.Services;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.CodeRule.Controllers
{
    [ApiRoute(BasePath = "/api/CodeRule", Name = "CodeRule", Description = "编码规则管理端点",
        Permission = PermissionCodes.CodeRuleView)]
    public class CodeRuleController : ApiEndpoint
    {
        private CodeRuleService? _service;
        private ISqlSugarClient? _db;

        private ISqlSugarClient DbClient => _db ??= GetService<ISqlSugarClient>();
        private CodeRuleService Service => _service ??= FindService<CodeRuleService>()
            ?? throw new InvalidOperationException("CodeRuleService 未注册。");

        public CodeRuleController() { }

        public CodeRuleController(CodeRuleService service, ISqlSugarClient db)
        {
            _service = service;
            _db = db;
        }

        [ApiFunction(Route = "/options", Method = "GET", Description = "下拉框选项")]
        public async Task<ApiResponse<List<object>>> Options()
        {
            var rules = await DbClient.Queryable<ACL.SharedEntities.CodeRule>().ToListAsync();
            var options = rules.Select(r => (object)new
            {
                label = $"{r.Code} - {r.Name}",
                value = r.Code
            }).ToList();
            return Ok(options);
        }

        [ApiFunction(Route = "/generate", Method = "GET", Description = "生成编码")]
        public async Task<ApiResponse<string>> Generate(string ruleCode)
        {
            var code = await Service.GenerateCodeAsync(ruleCode);
            return Ok(code);
        }

        [ApiFunction(Route = "/generate-batch", Method = "POST", Description = "批量生成编码（一次占连续流水）")]
        public async Task<ApiResponse<IReadOnlyList<string>>> GenerateBatch(string ruleCode, int count)
        {
            var codes = await Service.GenerateCodesAsync(ruleCode, count);
            return Ok(codes);
        }

        [ApiFunction(Route = "/preview", Method = "GET", Description = "预览编码")]
        public async Task<ApiResponse<string>> Preview(string ruleCode)
        {
            var code = await Service.PreviewCodeAsync(ruleCode);
            return Ok(code);
        }

        [ApiFunction(Route = "/algorithms", Method = "GET", Description = "可用算法列表")]
        public ApiResponse<List<AlgorithmInfo>> Algorithms()
        {
            return Ok(Service.GetAvailableAlgorithms());
        }

        [ApiFunction(Route = "/transforms", Method = "GET", Description = "可用段加工列表")]
        public ApiResponse<List<CodeSegmentTransformInfo>> Transforms()
        {
            return Ok(Service.GetAvailableTransforms());
        }
    }
}
