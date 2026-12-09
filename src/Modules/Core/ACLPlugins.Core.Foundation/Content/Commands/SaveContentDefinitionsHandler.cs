using System.Reflection;
using System.Text.Json.Nodes;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Commands;
using ACL.SharedEntities;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.Content.Commands;

/// <summary>统一表格的一次保存；逐项权限与原有命令一致，所有写入同一事务。</summary>
[Command(Label = "保存模型定义")]
public sealed class SaveContentDefinitionsHandler(IServiceProvider services, IUnitOfWorkManager transactions)
    : ICommandHandler, ICommandPermissionSource
{
    public IReadOnlyList<string> GetRequiredPermissions(string payloadJson)
        => Operations(Parse(payloadJson)).Select(operation =>
            operation.Handler.GetCustomAttribute<CommandAttribute>()!.PermissionCode!).Distinct().ToArray();

    public async Task<object?> HandleAsync(string payloadJson)
    {
        var operations = Operations(Parse(payloadJson)).ToList();
        await transactions.ExecuteTransactionAsync(async () =>
        {
            foreach (var operation in operations)
            {
                var handler = (ICommandHandler)services.GetRequiredService(operation.Handler);
                var result = await handler.HandleAsync(operation.Row.ToJsonString());
                if (result is CommandResult { SuccessStatus: false })
                    throw new InvalidRequestException("保存模型定义失败，请检查提交的定义。");
            }
        }, typeof(ContentCatalogRecord), typeof(ContentGroupRecord), typeof(ContentTypeRecord),
            typeof(ContentFieldRecord), typeof(ContentPartRecord), typeof(ContentTypePartRecord));
        return CommandResult.Ok();
    }

    private static JsonObject Parse(string payloadJson)
        => JsonNode.Parse(payloadJson) as JsonObject ?? throw new InvalidRequestException("保存载荷必须为对象。");

    private static IEnumerable<(Type Handler, JsonObject Row)> Operations(JsonObject payload)
    {
        var fields = payload["kind"]?.GetValue<string>() switch
        {
            "models" => false,
            "fields" => true,
            _ => throw new InvalidRequestException("未知的模型定义表格。")
        };
        // 删除先执行，允许在同一次保存中移除旧定义再创建同编码的新定义。
        foreach (var change in new[] { "deletes", "inserts", "updates" })
        {
            if (payload[change] is not JsonArray rows)
                throw new InvalidRequestException($"{change} 必须为数组。");
            var type = (fields, change) switch
            {
                (false, "inserts") => typeof(AddContentTypeHandler),
                (false, "updates") => typeof(UpdateContentTypeHandler),
                (false, "deletes") => typeof(DeleteContentTypeHandler),
                (true, "inserts") => typeof(AddContentFieldHandler),
                (true, "updates") => typeof(UpdateContentFieldHandler),
                _ => typeof(DeleteContentFieldHandler)
            };
            foreach (var row in rows)
                yield return (type, row as JsonObject ?? throw new InvalidRequestException("保存行必须为对象。"));
        }
    }
}
