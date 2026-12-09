using System.Text.Json.Nodes;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Content.Handlers;

namespace ACLPlugins.Core.Foundation.Content.Controllers
{
    /// <summary>校验失败的统一响应：data.fieldErrors 按表单 propertyName 分组，前端据此标红格子。</summary>
    internal static class ContentValidationResponse
    {
        public static ApiResponse<JsonObject> Failed(ContentValidateResult result)
        {
            var fieldErrors = new JsonObject();
            foreach (var failure in result.Errors)
            {
                var members = failure.MemberNames.Length == 0 ? new[] { string.Empty } : failure.MemberNames;
                foreach (var member in members)
                {
                    if (fieldErrors[member] is not JsonArray list)
                    {
                        list = new JsonArray();
                        fieldErrors[member] = list;
                    }
                    list.Add(failure.Message);
                }
            }

            return new ApiResponse<JsonObject>(false, new JsonObject { ["fieldErrors"] = fieldErrors }, result.Summary, "ValidationFailed");
        }
    }
}
