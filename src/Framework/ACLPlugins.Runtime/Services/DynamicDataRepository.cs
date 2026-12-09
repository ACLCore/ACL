using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core;
using ACLPlugins.Data;
using ACLPlugins.Abstractions;
using SqlSugar;

namespace ACLPlugins.Runtime.Services
{
    public class DynamicDataRepository : IDynamicDataRepository
    {
        private readonly ISqlSugarClient _db;
        private readonly IRepository<AppDocument> _documents;

        public DynamicDataRepository(ISqlSugarClient db, IRepository<AppDocument> documents)
        {
            _db = db;
            _documents = documents;
        }

        public async Task<List<JsonNode>> GetRecordsAsync(string entityName, string? filterQuery)
        {
            var query = _db.Queryable<AppDocument>().Where(d => d.DocumentType == entityName);
            
            if (!string.IsNullOrEmpty(filterQuery))
            {
                query = query.Where(d => d.DataJson.Contains(filterQuery));
            }

            var records = await query.ToListAsync();
            return MapToJsonNodes(records);
        }

        public async Task<PagedResult<JsonNode>> GetRecordsPagedAsync(
            string entityName, string? filterQuery, string? orderBy, int pageIndex, int pageSize)
        {
            var query = _db.Queryable<AppDocument>().Where(d => d.DocumentType == entityName);

            if (!string.IsNullOrEmpty(filterQuery))
            {
                query = query.Where(d => d.DataJson.Contains(filterQuery));
            }

            // 支持按元数据字段排序（UpdatedAt / DocumentKey），默认按 UpdatedAt 降序
            if (!string.IsNullOrWhiteSpace(orderBy))
            {
                query = query.OrderBy(orderBy);
            }
            else
            {
                query = query.OrderBy(d => d.UpdatedAt, OrderByType.Desc);
            }

            RefAsync<int> total = 0;
            var records = await query.ToPageListAsync(pageIndex, pageSize, total);
            var items = MapToJsonNodes(records);

            return new PagedResult<JsonNode>
            {
                Items = items,
                Total = total.Value,
                PageIndex = pageIndex,
                PageSize = pageSize
            };
        }

        public async Task<JsonNode?> GetRecordAsync(string entityName, string documentKey)
        {
            var record = await _db.Queryable<AppDocument>().FirstAsync(d => d.DocumentType == entityName && d.DocumentKey == documentKey);
            if (record == null) return null;
            
            var node = JsonNode.Parse(record.DataJson);
            if (node is JsonObject obj)
            {
                obj["_id"] = record.DocumentKey;
                obj["_updatedAt"] = record.UpdatedAt;
            }
            return node;
        }

        public async Task<string> CreateRecordAsync(string entityName, JsonNode data)
        {
            string documentKey = Guid.NewGuid().ToString("N");
            var record = new AppDocument
            {
                DocumentType = entityName,
                DocumentKey = documentKey,
                DataJson = data.ToJsonString(new JsonSerializerOptions { WriteIndented = false }),
                ModuleName = "DynamicAPI",
                AssemblyName = "DynamicAPI",
                UpdatedAt = DateTime.UtcNow
            };

            await _documents.InsertAsync(record);
            return documentKey;
        }

        public async Task<bool> UpdateRecordAsync(string entityName, string documentKey, JsonNode data)
        {
            var record = await _db.Queryable<AppDocument>().FirstAsync(d => d.DocumentType == entityName && d.DocumentKey == documentKey);
            if (record == null) return false;

            record.DataJson = data.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
            record.UpdatedAt = DateTime.UtcNow;

            await _documents.UpdateAsync(record);
            return true;
        }

        public async Task<bool> DeleteRecordAsync(string entityName, string documentKey)
        {
            var matches = await _documents.GetListAsync(d => d.DocumentType == entityName && d.DocumentKey == documentKey);
            if (matches.Count == 0) return false;
            await _documents.DeleteManyAsync(matches);
            return true;
        }

        public async Task SaveSchemaAsync(string entityName, JsonNode schemaJson)
        {
            var record = await _db.Queryable<AppDocument>().FirstAsync(d => d.DocumentType == "System.Schema" && d.DocumentKey == entityName);
            if (record == null)
            {
                record = new AppDocument
                {
                    DocumentType = "System.Schema",
                    DocumentKey = entityName,
                    ModuleName = "DynamicAPI",
                    AssemblyName = "DynamicAPI",
                    UpdatedAt = DateTime.UtcNow,
                    DataJson = schemaJson.ToJsonString()
                };
                await _documents.InsertAsync(record);
            }
            else
            {
                record.DataJson = schemaJson.ToJsonString();
                record.UpdatedAt = DateTime.UtcNow;
                await _documents.UpdateAsync(record);
            }
        }

        public async Task<JsonNode?> GetSchemaAsync(string entityName)
        {
            var record = await _db.Queryable<AppDocument>().FirstAsync(d => d.DocumentType == "System.Schema" && d.DocumentKey == entityName);
            if (record == null) return null;
            return JsonNode.Parse(record.DataJson);
        }

        private static List<JsonNode> MapToJsonNodes(List<AppDocument> records)
        {
            var results = new List<JsonNode>();
            foreach (var record in records)
            {
                var node = JsonNode.Parse(record.DataJson);
                if (node is JsonObject obj)
                {
                    obj["_id"] = record.DocumentKey;
                    obj["_updatedAt"] = record.UpdatedAt;
                    results.Add(obj);
                }
                else if (node != null)
                {
                    results.Add(node);
                }
            }
            return results;
        }
    }
}
