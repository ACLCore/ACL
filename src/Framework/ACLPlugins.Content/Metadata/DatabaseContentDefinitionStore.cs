using System.Text.Json;
using System.Text.Json.Nodes;
using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Metadata.Records;
using ACLPlugins.Content.Settings;
using ACLPlugins.Data;
using SqlSugar;

namespace ACLPlugins.Core.Content.Metadata
{
    /// <summary>
    /// 定义分行存放：模型、字段、组件、分组各一张表。
    /// 和模型同名的那一层只是字段的容器，不写组件行。并发戳在 SYS_CONTENT_CATALOG。
    /// </summary>
    public sealed class DatabaseContentDefinitionStore : IContentDefinitionStore
    {
        public const string NoDocumentIdentifier = "0";
        public const string SystemParamGroup = "系统参数";

        private readonly ISqlSugarClient _db;
        private readonly IRepository<ContentCatalogRecord> _catalogs;
        private readonly IRepository<ContentGroupRecord> _groups;
        private readonly IRepository<ContentTypeRecord> _types;
        private readonly IRepository<ContentFieldRecord> _fields;
        private readonly IRepository<ContentPartRecord> _parts;
        private readonly IRepository<ContentTypePartRecord> _attachments;

        public DatabaseContentDefinitionStore(
            ISqlSugarClient db,
            IRepository<ContentCatalogRecord> catalogs,
            IRepository<ContentGroupRecord> groups,
            IRepository<ContentTypeRecord> types,
            IRepository<ContentFieldRecord> fields,
            IRepository<ContentPartRecord> parts,
            IRepository<ContentTypePartRecord> attachments)
        {
            _db = db;
            _catalogs = catalogs;
            _groups = groups;
            _types = types;
            _fields = fields;
            _parts = parts;
            _attachments = attachments;
        }

        public async Task<ContentDefinitionDocument> LoadAsync()
        {
            var catalog = await FindCatalogAsync();
            var record = new ContentDefinitionRecord();
            var types = await _db.Queryable<ContentTypeRecord>().ToListAsync();
            var fields = await _db.Queryable<ContentFieldRecord>().ToListAsync();
            var parts = await _db.Queryable<ContentPartRecord>().ToListAsync();
            var attachments = await _db.Queryable<ContentTypePartRecord>().ToListAsync();
            var groups = await _db.Queryable<ContentGroupRecord>().ToListAsync();

            foreach (var part in parts)
            {
                record.ContentPartDefinitionRecords.Add(new ContentPartDefinitionRecord
                {
                    Name = part.Code,
                    Settings = ParseObject(part.SettingsJson),
                    ContentPartFieldDefinitionRecords = fields
                        .Where(f => f.TypeCode.Length == 0 && string.Equals(f.PartCode, part.Code, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(f => f.Position)
                        .Select(ToField)
                        .ToList()
                });
            }

            foreach (var type in types.OrderBy(t => t.Code, StringComparer.Ordinal))
            {
                var ownFields = fields
                    .Where(f => string.Equals(f.TypeCode, type.Code, StringComparison.OrdinalIgnoreCase) && f.PartCode.Length == 0)
                    .OrderBy(f => f.Position)
                    .ThenBy(f => f.Code, StringComparer.Ordinal)
                    .Select(ToField)
                    .ToList();
                var partRecords = new List<ContentTypePartDefinitionRecord>();
                var storedPart = parts.Any(p => string.Equals(p.Code, type.Code, StringComparison.OrdinalIgnoreCase));
                if (!storedPart)
                {
                    var display = string.IsNullOrWhiteSpace(type.Name) ? type.Code : type.Name;
                    record.ContentPartDefinitionRecords.Add(new ContentPartDefinitionRecord
                    {
                        Name = type.Code,
                        Settings = new JsonObject
                        {
                            [nameof(ContentPartSettings)] = new JsonObject { ["DisplayName"] = display }
                        },
                        ContentPartFieldDefinitionRecords = ownFields
                    });
                    partRecords.Add(new ContentTypePartDefinitionRecord { Name = type.Code, PartName = type.Code });
                }

                partRecords.AddRange(attachments
                    .Where(a => string.Equals(a.TypeCode, type.Code, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(a => AttachmentOrder(a.SettingsJson))
                    .ThenBy(a => a.AttachName, StringComparer.Ordinal)
                    .Select(a => new ContentTypePartDefinitionRecord
                    {
                        Name = a.AttachName,
                        PartName = a.PartCode,
                        Settings = ParseObject(a.SettingsJson)
                    }));

                record.ContentTypeDefinitionRecords.Add(new ContentTypeDefinitionRecord
                {
                    Id = type.Id,
                    Name = type.Code,
                    DisplayName = type.Name,
                    Settings = TypeSettingsFromRow(type, groups),
                    ContentTypePartDefinitionRecords = partRecords
                });
            }

            return new ContentDefinitionDocument(record, catalog?.ETag ?? NoDocumentIdentifier);
        }

        public async Task SaveAsync(ContentDefinitionDocument document)
        {
            ArgumentNullException.ThrowIfNull(document);

            var ownPartNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var type in document.Record.ContentTypeDefinitionRecords)
            {
                foreach (var attach in type.ContentTypePartDefinitionRecords)
                {
                    if (IsOwn(type.Name, attach))
                        ownPartNames.Add(attach.PartName);
                }
            }
            foreach (var part in document.Record.ContentPartDefinitionRecords.Where(p => ownPartNames.Contains(p.Name)))
            {
                var columns = part.ContentPartFieldDefinitionRecords.Select((f, i) => ToFieldRow("", part.Name, f, i))
                    .Count(f => f.Filterable && !ACLPlugins.Core.Content.ContentIndexTable.IsMultiValue(f.FieldType));
                if (columns > ContentPartFieldSettings.MaxFilterableSingleValueFields)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(
                        $"模型 {part.Name} 有 {columns} 个可筛选的单值字段，最多 {ContentPartFieldSettings.MaxFilterableSingleValueFields} 个，请把用不到的字段改成不可筛选。");
            }

            // 先删旧记录再插入新记录和版本号更新，放在同一个事务里，避免中途报错把原有定义删空
            using (var uow = new SqlSugarUnitOfWork<ContentCatalogRecord>(_db))
            {
                await uow.BeginTransactionAsync();

                var catalog = await FindCatalogAsync();
                if ((catalog?.ETag ?? NoDocumentIdentifier) != document.Identifier)
                    throw OptimisticConcurrencyException.StaleData();

                // 字段 Id 是值索引的 FieldId、模型索引表的列名，模型 Id 是模型索引表的表名：整份重写时按编码沿用原 Id。
                var typeIds = (await _db.Queryable<ContentTypeRecord>().ToListAsync())
                    .GroupBy(t => t.Code, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
                var fieldIds = (await _db.Queryable<ContentFieldRecord>().ToListAsync())
                    .GroupBy(FieldKey, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

                async Task InsertFieldAsync(ContentFieldRecord row)
                {
                    if (fieldIds.TryGetValue(FieldKey(row), out var id))
                        row.Id = id;
                    await _fields.InsertAsync(row);
                }

                await _fields.HardDeleteAsync(_ => true);
                await _attachments.HardDeleteAsync(_ => true);
                await _parts.HardDeleteAsync(_ => true);
                await _types.HardDeleteAsync(_ => true);

                foreach (var part in document.Record.ContentPartDefinitionRecords)
                {
                    var ownedOnly = ownPartNames.Contains(part.Name)
                        && !document.Record.ContentTypeDefinitionRecords.Any(type =>
                            type.ContentTypePartDefinitionRecords.Any(attach =>
                                string.Equals(attach.PartName, part.Name, StringComparison.OrdinalIgnoreCase) && !IsOwn(type.Name, attach)));
                    if (ownedOnly)
                    {
                        var owner = document.Record.ContentTypeDefinitionRecords.First(type =>
                            type.ContentTypePartDefinitionRecords.Any(attach => IsOwn(type.Name, attach) && string.Equals(attach.PartName, part.Name, StringComparison.OrdinalIgnoreCase)));
                        for (var i = 0; i < part.ContentPartFieldDefinitionRecords.Count; i++)
                            await InsertFieldAsync(ToFieldRow(owner.Name, "", part.ContentPartFieldDefinitionRecords[i], i));
                        continue;
                    }

                    await _parts.InsertAsync(new ContentPartRecord
                    {
                        Code = part.Name,
                        SettingsJson = part.Settings?.ToJsonString() ?? "{}"
                    });
                    for (var i = 0; i < part.ContentPartFieldDefinitionRecords.Count; i++)
                        await InsertFieldAsync(ToFieldRow("", part.Name, part.ContentPartFieldDefinitionRecords[i], i));
                }

                foreach (var type in document.Record.ContentTypeDefinitionRecords)
                {
                    var settings = type.Settings?.DeepClone() as JsonObject ?? new JsonObject();
                    var row = new ContentTypeRecord
                    {
                        Code = type.Name,
                        Name = string.IsNullOrWhiteSpace(type.DisplayName) ? type.Name : type.DisplayName!,
                        Description = ReadSetting(settings, nameof(ContentTypeSettings), nameof(ContentTypeSettings.Description)),
                        Creatable = ReadBool(settings, nameof(ContentTypeSettings), nameof(ContentTypeSettings.Creatable)),
                        Listable = ReadBool(settings, nameof(ContentTypeSettings), nameof(ContentTypeSettings.Listable)),
                        IsSystemDefined = ReadBool(settings, nameof(ContentSettings), nameof(ContentSettings.IsSystemDefined)),
                        GroupCode = await GroupCodeForAsync(settings)
                    };
                    StripTypeColumns(settings);
                    row.SettingsJson = settings.ToJsonString();
                    if (typeIds.TryGetValue(row.Code, out var typeId))
                        row.Id = typeId;
                    await _types.InsertAsync(row);

                    foreach (var attach in type.ContentTypePartDefinitionRecords.Where(attach => !IsOwn(type.Name, attach)))
                    {
                        await _attachments.InsertAsync(new ContentTypePartRecord
                        {
                            TypeCode = type.Name,
                            AttachName = string.IsNullOrWhiteSpace(attach.Name) ? attach.PartName : attach.Name,
                            PartCode = attach.PartName,
                            SettingsJson = attach.Settings?.ToJsonString() ?? "{}"
                        });
                    }
                }

                if (catalog == null)
                    await _catalogs.InsertAsync(new ContentCatalogRecord());
                else
                {
                    catalog.UpdatedAt = DateTime.UtcNow;
                    await _catalogs.UpdateAsync(catalog);
                }

                await uow.CommitTransactionAsync();
            }

            await ACLPlugins.Core.Content.ContentIndexTable.SyncAsync(_db);
        }

        public async Task<string> GetIdentifierAsync()
        {
            var catalog = await FindCatalogAsync();
            return catalog?.ETag ?? NoDocumentIdentifier;
        }

        public async Task<IReadOnlyList<ContentGroupRecord>> ListGroupsAsync()
        {
            await EnsureGroupAsync(SystemParamGroup, SystemParamGroup, "");
            var rows = await _groups.GetListAsync(_ => true);
            return rows.OrderBy(g => g.Sort).ThenBy(g => g.Name, StringComparer.Ordinal).ToList();
        }

        public async Task SaveGroupAsync(string code, string name, string? parentCode)
        {
            code = code.Trim();
            name = name.Trim();
            if (code.Length == 0 || name.Length == 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("分组编码和名称不能为空。");
            if (name == "未分组" || code == "未分组")
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("分组不能叫未分组。");

            var parent = parentCode?.Trim() ?? "";
            if (string.Equals(code, SystemParamGroup, StringComparison.Ordinal))
                parent = "";
            var existing = (await _groups.GetListAsync(g => g.Code == code)).FirstOrDefault();
            if (existing == null)
            {
                var siblings = await _groups.GetListAsync(g => g.ParentCode == parent);
                await _groups.InsertAsync(new ContentGroupRecord
                {
                    Code = code,
                    Name = name,
                    ParentCode = parent,
                    Sort = siblings.Count == 0 ? 0 : siblings.Max(g => g.Sort) + 1
                });
                return;
            }

            existing.Name = name;
            existing.ParentCode = parent;
            await _groups.UpdateAsync(existing);
        }

        public async Task DeleteGroupAsync(string code)
        {
            if (string.Equals(code, SystemParamGroup, StringComparison.Ordinal))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("系统参数不能删除。");
            var children = await _groups.GetListAsync(g => g.ParentCode == code);
            if (children.Count > 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("分组下面还有子分组，不能删除。");
            var types = await _db.Queryable<ContentTypeRecord>().Where(t => t.GroupCode == code).AnyAsync();
            if (types)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("分组下面还有模型，不能删除。");
            await _groups.DeleteAsync(g => g.Code == code);
        }

        private async Task<string> GroupCodeForAsync(JsonObject settings)
        {
            var category = ReadSetting(settings, nameof(ContentTypeSettings), nameof(ContentTypeSettings.Category));
            var group = ReadSetting(settings, nameof(ContentTypeSettings), nameof(ContentTypeSettings.Group));
            if (string.Equals(category, SystemParamGroup, StringComparison.Ordinal))
            {
                await EnsureGroupAsync(SystemParamGroup, SystemParamGroup, "");
                if (!string.IsNullOrWhiteSpace(group))
                {
                    await EnsureGroupAsync(group.Trim(), group.Trim(), SystemParamGroup);
                    return group.Trim();
                }
                return SystemParamGroup;
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                await EnsureGroupAsync(category.Trim(), category.Trim(), "");
                return category.Trim();
            }

            return "";
        }

        private async Task EnsureGroupAsync(string code, string name, string parent)
        {
            var existing = (await _groups.GetListAsync(g => g.Code == code)).FirstOrDefault();
            if (existing != null) return;
            await SaveGroupAsync(code, name, parent);
        }

        private async Task<ContentCatalogRecord?> FindCatalogAsync()
        {
            var rows = await _catalogs.GetListAsync(_ => true);
            return rows.Count == 0 ? null : rows[0];
        }

        private static string FieldKey(ContentFieldRecord row) => row.TypeCode + "\u0001" + row.PartCode + "\u0001" + row.Code;

        private static bool IsOwn(string typeName, ContentTypePartDefinitionRecord attach)
            => string.Equals(attach.Name, typeName, StringComparison.OrdinalIgnoreCase)
               && string.Equals(attach.PartName, typeName, StringComparison.OrdinalIgnoreCase);

        private static ContentFieldRecord ToFieldRow(string typeCode, string partCode, ContentPartFieldDefinitionRecord field, int index)
        {
            var settings = field.Settings?.DeepClone() as JsonObject ?? new JsonObject();
            var common = settings[nameof(ContentPartFieldSettings)] as JsonObject;
            var content = settings[nameof(ContentSettings)] as JsonObject;
            var row = new ContentFieldRecord
            {
                TypeCode = typeCode,
                PartCode = partCode,
                Code = field.Name,
                Name = JsonText(common, "DisplayName") ?? field.Name,
                FieldType = field.FieldName,
                Required = JsonBool(common, "Required"),
                Filterable = JsonBool(common, "Filterable"),
                Position = int.TryParse(JsonText(common, "Position"), out var position) ? position : index,
                IsSystemDefined = JsonBool(content, "IsSystemDefined")
            };
            StripFieldColumns(settings);
            row.SettingsJson = settings.ToJsonString();
            return row;
        }

        private static int AttachmentOrder(string? json)
        {
            var text = ReadSetting(ParseObject(json), nameof(ContentTypePartSettings), nameof(ContentTypePartSettings.Position));
            return int.TryParse(text, out var position) ? position : 0;
        }

        private static ContentPartFieldDefinitionRecord ToField(ContentFieldRecord row)
        {
            var settings = ParseObject(row.SettingsJson);
            var common = settings[nameof(ContentPartFieldSettings)] as JsonObject ?? new JsonObject();
            common[nameof(ContentPartFieldSettings.DisplayName)] = row.Name;
            common[nameof(ContentPartFieldSettings.Required)] = row.Required;
            common[nameof(ContentPartFieldSettings.Filterable)] = row.Filterable;
            common[nameof(ContentPartFieldSettings.Position)] = row.Position.ToString();
            settings[nameof(ContentPartFieldSettings)] = common;

            var content = settings[nameof(ContentSettings)] as JsonObject ?? new JsonObject();
            content[nameof(ContentSettings.IsSystemDefined)] = row.IsSystemDefined;
            settings[nameof(ContentSettings)] = content;

            return new ContentPartFieldDefinitionRecord
            {
                Id = row.Id,
                Name = row.Code,
                FieldName = row.FieldType,
                Settings = settings
            };
        }

        private static JsonObject TypeSettingsFromRow(ContentTypeRecord type, IReadOnlyList<ContentGroupRecord> groups)
        {
            var settings = ParseObject(type.SettingsJson);
            var typeSettings = settings[nameof(ContentTypeSettings)] as JsonObject ?? new JsonObject();
            typeSettings.Remove("Stereotype");
            typeSettings.Remove(nameof(ContentTypeSettings.Description));
            typeSettings.Remove(nameof(ContentTypeSettings.Creatable));
            typeSettings.Remove(nameof(ContentTypeSettings.Listable));
            typeSettings.Remove(nameof(ContentTypeSettings.Category));
            typeSettings.Remove(nameof(ContentTypeSettings.Group));
            if (!string.IsNullOrEmpty(type.Description))
                typeSettings[nameof(ContentTypeSettings.Description)] = type.Description;
            typeSettings[nameof(ContentTypeSettings.Creatable)] = type.Creatable;
            typeSettings[nameof(ContentTypeSettings.Listable)] = type.Listable;
            ApplyGroup(typeSettings, type.GroupCode, groups);
            settings[nameof(ContentTypeSettings)] = typeSettings;

            var common = settings[nameof(ContentSettings)] as JsonObject ?? new JsonObject();
            common[nameof(ContentSettings.IsSystemDefined)] = type.IsSystemDefined;
            settings[nameof(ContentSettings)] = common;
            return settings;
        }

        private static void ApplyGroup(JsonObject typeSettings, string groupCode, IReadOnlyList<ContentGroupRecord> groups)
        {
            if (string.IsNullOrEmpty(groupCode))
                return;

            var parent = groups.FirstOrDefault(g => string.Equals(g.Code, groupCode, StringComparison.Ordinal))?.ParentCode ?? "";
            if (string.Equals(groupCode, SystemParamGroup, StringComparison.Ordinal)
                || string.Equals(parent, SystemParamGroup, StringComparison.Ordinal))
            {
                typeSettings[nameof(ContentTypeSettings.Category)] = SystemParamGroup;
                if (!string.Equals(groupCode, SystemParamGroup, StringComparison.Ordinal))
                    typeSettings[nameof(ContentTypeSettings.Group)] = groupCode;
                return;
            }

            typeSettings[nameof(ContentTypeSettings.Category)] = groupCode;
        }

        private static void StripTypeColumns(JsonObject settings)
        {
            if (settings[nameof(ContentTypeSettings)] is JsonObject typeSettings)
            {
                typeSettings.Remove("Stereotype");
                typeSettings.Remove(nameof(ContentTypeSettings.Description));
                typeSettings.Remove(nameof(ContentTypeSettings.Creatable));
                typeSettings.Remove(nameof(ContentTypeSettings.Listable));
                typeSettings.Remove(nameof(ContentTypeSettings.Category));
                typeSettings.Remove(nameof(ContentTypeSettings.Group));
                if (typeSettings.Count == 0)
                    settings.Remove(nameof(ContentTypeSettings));
            }

            if (settings[nameof(ContentSettings)] is JsonObject common)
            {
                common.Remove(nameof(ContentSettings.IsSystemDefined));
                if (common.Count == 0)
                    settings.Remove(nameof(ContentSettings));
            }
        }

        private static void StripFieldColumns(JsonObject settings)
        {
            if (settings[nameof(ContentPartFieldSettings)] is JsonObject common)
            {
                common.Remove(nameof(ContentPartFieldSettings.DisplayName));
                common.Remove(nameof(ContentPartFieldSettings.Required));
                common.Remove(nameof(ContentPartFieldSettings.Filterable));
                common.Remove(nameof(ContentPartFieldSettings.Position));
                if (common.Count == 0)
                    settings.Remove(nameof(ContentPartFieldSettings));
            }

            if (settings[nameof(ContentSettings)] is JsonObject content)
            {
                content.Remove(nameof(ContentSettings.IsSystemDefined));
                if (content.Count == 0)
                    settings.Remove(nameof(ContentSettings));
            }
        }

        private static JsonObject ParseObject(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new JsonObject();
            try
            {
                return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
            }
            catch (JsonException)
            {
                return new JsonObject();
            }
        }

        private static string? ReadSetting(JsonObject settings, string section, string name)
        {
            if (settings[section] is not JsonObject obj) return null;
            return JsonText(obj, name);
        }

        private static string? JsonText(JsonObject? obj, string name)
        {
            if (obj?[name] is not JsonValue value) return null;
            return value.TryGetValue<string>(out var text) ? text : value.ToString();
        }

        private static bool JsonBool(JsonObject? obj, string name)
        {
            if (obj?[name] is not JsonValue value) return false;
            if (value.TryGetValue<bool>(out var flag)) return flag;
            return bool.TryParse(value.ToString(), out var parsed) && parsed;
        }

        private static bool ReadBool(JsonObject settings, string section, string name)
        {
            if (settings[section] is not JsonObject obj) return false;
            return JsonBool(obj, name);
        }
    }
}
