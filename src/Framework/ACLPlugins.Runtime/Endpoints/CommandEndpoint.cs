using System.Text.Json;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Endpoints
{
    /// <summary>
    /// 统一命令网关。
    /// 所有写操作/业务命令经 HTTP 管道鉴权后由 <see cref="ICommandDispatcher"/> 分发；
    /// 具体命令权限在调度器内校验，网关层仅要求已登录。
    /// </summary>
    [ApiRoute(BasePath = "/api/command", Name = "CommandGateway", Description = "统一命令执行网关")]
    public class CommandEndpoint : ApiEndpoint
    {
        /// <summary>
        /// 执行命令。
        /// </summary>
        [ApiFunction(Route = "/execute", Method = "POST", Description = "执行已注册命令", CheckPermission = false)]
        public async Task<ApiResponse<object>> Execute(CommandExecuteRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.CommandName))
            {
                return Fail<object>("commandName 不能为空。", KnownErrorCodes.InvalidArgument);
            }

            var commandName = request.CommandName.Trim();
            var descriptors = GetService<IEnumerable<ICommandHandlerDescriptor>>();
            if (CommandHandlerMetadata.RequiresBlazorCircuit(descriptors, commandName))
            {
                return Fail<object>(
                    "该命令必须在 Blazor 页面上下文中执行，请使用 HostUI.dispatchCommand。",
                    KnownErrorCodes.RequiresBlazorCircuit);
            }

            var payloadJson = request.Payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? "{}"
                : request.Payload.GetRawText();

            var dispatcher = GetService<ICommandDispatcher>();
            var result = await dispatcher.DispatchAsync(commandName, payloadJson);

            if (!result.SuccessStatus)
            {
                var failed = ClientErrorMappers.Required(FindService<IClientErrorMapper>())
                    .Failure(result.Message ?? "命令执行失败", result.Code ?? KnownErrorCodes.CommandFailed);
                return new ApiResponse<object> { IsSuccess = false, Data = result.Data, Error = failed.Error };
            }

            return Ok(ToResponseData(result));
        }

        private static object ToResponseData(CommandResult result)
        {
            if (result.Data != null)
            {
                return result.Data;
            }

            return new
            {
                success = true,
                message = result.Message,
                refreshTable = result.RefreshTable,
                action = result.Action,
                url = result.Url
            };
        }
    }

    /// <summary>
    /// 命令执行请求体。
    /// </summary>
    public class CommandExecuteRequest
    {
        public string CommandName { get; set; } = string.Empty;

        public JsonElement Payload { get; set; }
    }
}
