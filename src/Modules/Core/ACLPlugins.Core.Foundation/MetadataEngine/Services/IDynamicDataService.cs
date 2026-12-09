using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ACLPlugins.Data;

namespace ACLPlugins.Core.Foundation.MetadataEngine.Services
{
    public interface IDynamicDataService
    {
        Task<List<JsonNode>> GetRecordsAsync(string entityName, string? filterQuery);
        Task<PagedResult<JsonNode>> GetRecordsPagedAsync(string entityName, string? filterQuery, string? orderBy, int pageIndex, int pageSize);
        Task<JsonNode?> GetRecordAsync(string entityName, string documentKey);
        Task<JsonNode> CreateRecordAsync(string entityName, JsonNode data);
        Task<JsonNode> UpdateRecordAsync(string entityName, string documentKey, JsonNode data);
        Task<bool> DeleteRecordAsync(string entityName, string documentKey);
        Task SaveSchemaAsync(string entityName, JsonNode schemaJson);
        Task<JsonNode?> GetSchemaAsync(string entityName);
    }
}
