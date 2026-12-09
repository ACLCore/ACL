using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Data;
using ACLPlugins.Security;

namespace ACLPlugins.Material.Controllers;

[ApiRoute(BasePath = "/api/material/ai", Name = "MaterialAi", Description = "物料助手只读查询")]
public sealed class MaterialAiEndpoint : ApiEndpoint
{
    [ApiFunction(
        Route = "/items",
        Method = "GET",
        Description = "按编码或名称查询物料主数据",
        Permission = PermissionCodes.AiMaterialItemQuery)]
    [AiTool(
        "material.query_item",
        Description = "按关键字查询物料主数据（编码、名称、规格、型号）。没有库存数量和仓库分布。",
        PromptTitle = "查物料主数据")]
    public async Task<ApiResponse<object>> QueryItems(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return Fail<object>("请提供物料编码或名称关键字。", KnownErrorCodes.InvalidArgument);

        var key = keyword.Trim();
        var repo = GetService<IRepository<MItem>>();
        var rows = await repo.GetListAsync(x => x.Code.Contains(key) || x.Name.Contains(key));
        var data = rows
            .OrderBy(x => x.Code)
            .Take(20)
            .Select(x => new
            {
                id = x.Id.ToString(),
                code = x.Code,
                name = x.Name,
                specification = x.Specification,
                model = x.Model
            })
            .ToList();

        return Ok<object>(new { total = data.Count, items = data });
    }
}
