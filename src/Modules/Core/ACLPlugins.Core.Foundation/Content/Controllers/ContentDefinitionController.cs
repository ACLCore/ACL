using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Foundation.Content.Models;
using ACLPlugins.Core.Foundation.Content.Services;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Foundation.Content.Controllers
{
    /// <summary>模型定义页的目录和字段清单。写入仍走命令，打开原来的弹窗。</summary>
    [ApiRoute(BasePath = "/api/content/definition", Name = "ContentDefinition", Description = "内容模型定义")]
    public class ContentDefinitionController : ApiEndpoint
    {
        [ApiFunction(Route = "/catalog", Method = "GET", Description = "模型目录", Permission = PermissionCodes.ContentDefinitionView)]
        public async Task<ApiResponse<ContentDefinitionCatalogView>> Catalog()
        {
            var view = await GetService<ContentDefinitionCatalog>().BuildAsync();
            view.SaveCommand = typeof(Commands.SaveContentDefinitionsHandler).FullName!;
            return Ok(view);
        }

        [ApiFunction(Route = "/fields", Method = "GET", Description = "模型字段", Permission = PermissionCodes.ContentDefinitionView)]
        public async Task<ApiResponse<List<FieldRow>>> Fields(string contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType))
                return Fail<List<FieldRow>>("模型编码不能为空。", KnownErrorCodes.InvalidArgument);
            return Ok(await GetService<ContentDefinitionCatalog>().FieldsAsync(contentType));
        }
    }
}
