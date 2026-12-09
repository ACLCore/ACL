using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ACLPlugins.Core;
using ACLPlugins.Data;
using ACLPlugins.Abstractions;
using Json.Schema;

namespace ACLPlugins.Core.Foundation.MetadataEngine.Services
{
    public class DynamicDataService : IDynamicDataService
    {
        private readonly IDynamicDataRepository _repository;

        public DynamicDataService(IDynamicDataRepository repository)
        {
            _repository = repository;
        }

        public async Task<List<JsonNode>> GetRecordsAsync(string entityName, string? filterQuery)
        {
            return await _repository.GetRecordsAsync(entityName, filterQuery);
        }

        public async Task<PagedResult<JsonNode>> GetRecordsPagedAsync(
            string entityName, string? filterQuery, string? orderBy, int pageIndex, int pageSize)
        {
            return await _repository.GetRecordsPagedAsync(entityName, filterQuery, orderBy, pageIndex, pageSize);
        }

        public async Task<JsonNode?> GetRecordAsync(string entityName, string documentKey)
        {
            return await _repository.GetRecordAsync(entityName, documentKey);
        }

        public async Task<JsonNode> CreateRecordAsync(string entityName, JsonNode data)
        {
            await ValidateDataAsync(entityName, data);

            if (data is JsonObject obj)
            {
                obj.Remove("_id");
                obj.Remove("_updatedAt");
            }

            string key = await _repository.CreateRecordAsync(entityName, data);

            if (data is JsonObject outObj)
            {
                outObj["_id"] = key;
            }
            return data;
        }

        public async Task<JsonNode> UpdateRecordAsync(string entityName, string documentKey, JsonNode data)
        {
            await ValidateDataAsync(entityName, data);

            if (data is JsonObject obj)
            {
                obj.Remove("_id");
                obj.Remove("_updatedAt");
            }

            bool success = await _repository.UpdateRecordAsync(entityName, documentKey, data);
            if (!success)
            {
                throw new KeyNotFoundException($"Record {documentKey} not found in {entityName}");
            }

            if (data is JsonObject outObj)
            {
                outObj["_id"] = documentKey;
            }
            return data;
        }

        public async Task<bool> DeleteRecordAsync(string entityName, string documentKey)
        {
            return await _repository.DeleteRecordAsync(entityName, documentKey);
        }

        public async Task SaveSchemaAsync(string entityName, JsonNode schemaJson)
        {
            await _repository.SaveSchemaAsync(entityName, schemaJson);
        }

        public async Task<JsonNode?> GetSchemaAsync(string entityName)
        {
            return await _repository.GetSchemaAsync(entityName);
        }

        private async Task ValidateDataAsync(string entityName, JsonNode data)
        {
            var schemaNode = await GetSchemaAsync(entityName);
            if (schemaNode == null) 
            {
                return;
            }

            var schema = JsonSchema.FromText(schemaNode.ToJsonString());
            var jsonElement = JsonSerializer.Deserialize<JsonElement>(data);
            var results = schema.Evaluate(jsonElement, new EvaluationOptions { OutputFormat = OutputFormat.List });

            if (!results.IsValid)
            {
                var errors = new List<string>();
                if (results.Errors != null)
                {
                    errors.AddRange(results.Errors.Select(e => $"{e.Key}: {e.Value}"));
                }
                if (results.Details != null)
                {
                    foreach (var detail in results.Details)
                    {
                        if (detail.Errors != null)
                        {
                            errors.AddRange(detail.Errors.Select(e => $"{e.Key}: {e.Value}"));
                        }
                    }
                }
                
                throw new ValidationException(string.Join("; ", errors));
            }
        }
    }

    public sealed class ValidationException : ACLPlugins.Abstractions.Routing.AppException
    {
        public ValidationException(string message) : base(message, ACLPlugins.Abstractions.Routing.KnownErrorCodes.InvalidRequest) { }
    }
}
