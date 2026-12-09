using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using ACLPlugins.Data;
using Microsoft.Extensions.Options;

namespace ACLPlugins.Core.Content.Metadata
{
    /// <summary>
    /// 管理界面用的定义操作：建类型、挂部件、加字段…… 每个操作都是在 IContentDefinitionManager 上的一次幂等 Alter，
    /// 并守住两条规则：代码声明（IsSystemDefined）的不许删；给类型加字段时先保证内存里有同名容器，库里不另建组件行。
    /// </summary>
    public sealed class ContentDefinitionService
    {
        /// <summary>模型字段只提供标量数据类型；引用/分类选择器不出现在管理界面。</summary>
        private static readonly HashSet<string> AdminFieldTypes = new(StringComparer.Ordinal)
        {
            nameof(TextField),
            nameof(NumericField),
            nameof(BooleanField),
            nameof(DateTimeField),
            nameof(EnumField),
        };

        private readonly IContentDefinitionManager _manager;
        private readonly IRepository<ContentItemRecord> _items;
        private readonly ContentOptions _options;

        public ContentDefinitionService(IContentDefinitionManager manager, IRepository<ContentItemRecord> items, IOptions<ContentOptions> options)
        {
            _manager = manager;
            _items = items;
            _options = options.Value;
        }

        /// <summary>可供管理员选择的字段类型（仅文本/数值/布尔/日期/枚举）。</summary>
        public IReadOnlyList<string> GetFieldTypeNames()
            => _options.ContentFieldOptions
                .Select(o => o.Type.Name)
                .Where(AdminFieldTypes.Contains)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();

        /// <summary>代码里登记过的部件类型名（这些部件有类型化属性，界面上以只读方式呈现属性清单）。</summary>
        public IReadOnlyList<string> GetCodePartNames()
            => _options.ContentPartOptions.Select(o => o.Type.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();

        public bool IsCodePart(string partName) => _options.FindPartType(partName) != null;

        public async Task<ContentTypeDefinition> AddTypeAsync(string name, string? displayName, Action<ContentTypeSettings>? configure = null)
        {
            name = ToSafeName(name);
            if (await _manager.LoadTypeDefinitionAsync(name) != null)
                throw new ACLPlugins.Abstractions.Routing.DuplicateException($"内容类型 [{name}] 已存在。");

            var created = await _manager.AlterTypeDefinitionAsync(name, type =>
            {
                type.DisplayedAs(string.IsNullOrWhiteSpace(displayName) ? name : displayName!);
                type.MergeSettings<ContentTypeSettings>(s =>
                {
                    s.Creatable = true;
                    s.Listable = true;
                    configure?.Invoke(s);
                });
                // 类型自带一个同名部件，管理员直接往上加字段
                type.WithPart(name, p => p.WithPosition("0"));
            });

            await EnsureBaseFieldsAsync(name);
            return (await _manager.LoadTypeDefinitionAsync(name)) ?? created;
        }

        /// <summary>
        /// 确保类型的基础部件上拥有 Code（编码）与 Name（名称）两个基础字段。
        /// 若已有则保留既有配置，若缺失则自动补齐。
        /// </summary>
        public async Task EnsureBaseFieldsAsync(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return;
            var type = await _manager.LoadTypeDefinitionAsync(typeName);
            if (type == null) return;

            // 确保类型挂接了同名部件
            if (!type.Parts.Any(p => string.Equals(p.Name, typeName, StringComparison.OrdinalIgnoreCase)))
            {
                await _manager.AlterTypeDefinitionAsync(type.Name, t => t.WithPart(typeName, p => p.WithPosition("0")));
            }

            var part = await _manager.LoadPartDefinitionAsync(typeName);
            var fields = part?.Fields.ToList() ?? new List<ContentPartFieldDefinition>();

            var hasCode = fields.Any(f => string.Equals(f.Name, "Code", StringComparison.OrdinalIgnoreCase));
            var hasName = fields.Any(f => string.Equals(f.Name, "Name", StringComparison.OrdinalIgnoreCase));

            if (!hasCode)
            {
                await _manager.AlterPartDefinitionAsync(typeName, p => p.WithField("Code", f =>
                {
                    f.OfType(nameof(ACLPlugins.Content.Fields.TextField));
                    f.WithDisplayName("编码");
                    f.WithPosition("0");
                    f.WithSettings(new ContentPartFieldSettings
                    {
                        DisplayName = "编码",
                        Required = true,
                        Filterable = true,
                        Placeholder = "如 DEV-001",
                        Description = "系统唯一业务主键"
                    });
                }));
            }

            if (!hasName)
            {
                await _manager.AlterPartDefinitionAsync(typeName, p => p.WithField("Name", f =>
                {
                    f.OfType(nameof(ACLPlugins.Content.Fields.TextField));
                    f.WithDisplayName("名称");
                    f.WithPosition("1");
                    f.WithSettings(new ContentPartFieldSettings
                    {
                        DisplayName = "名称",
                        Required = true,
                        Filterable = true,
                        Placeholder = "显示名称",
                        Description = "业务显示名称"
                    });
                }));
            }
        }

        public static void ApplyAdminSettings(
            ContentTypeSettings settings,
            string? category,
            string? group,
            bool creatable,
            bool listable,
            string? description)
        {
            settings.Creatable = creatable;
            settings.Listable = listable;
            settings.Description = description;
            settings.Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            settings.Group = settings.Category == SystemParamCategory && !string.IsNullOrWhiteSpace(group)
                ? group.Trim()
                : null;
        }

        public async Task AlterTypeAsync(string name, string? displayName, ContentTypeSettings? settings)
        {
            var existing = await _manager.LoadTypeDefinitionAsync(name)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException($"内容类型 [{name}] 不存在。");

            await _manager.AlterTypeDefinitionAsync(existing.Name, type =>
            {
                if (!string.IsNullOrWhiteSpace(displayName)) type.DisplayedAs(displayName!);
                if (settings != null) type.WithSettings(settings);
            });
        }

        public async Task RemoveTypeAsync(string name)
        {
            var type = await _manager.LoadTypeDefinitionAsync(name);
            if (type == null) return;
            if (type.GetSettings<ContentSettings>().IsSystemDefined)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"内容类型 [{name}] 由代码定义，不能删除。");

            var rows = await _items.GetCountAsync(r => r.ContentType == type.Name && !r.IsDeleted);
            if (rows > 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"模型 [{type.Name}] 还有 {rows} 行数据，先删掉模型数据。");

            await _manager.DeleteTypeDefinitionAsync(type.Name);

            // 隐式同名部件只为这个类型服务，一起删掉（有人显式挂到别的类型上则保留）
            var samePart = await _manager.LoadPartDefinitionAsync(type.Name);
            if (samePart != null && !samePart.GetSettings<ContentSettings>().IsSystemDefined)
            {
                var others = await _manager.LoadTypeDefinitionsAsync();
                var stillUsed = others.Any(t => t.Parts.Any(p => string.Equals(p.PartDefinition.Name, samePart.Name, StringComparison.OrdinalIgnoreCase)));
                if (!stillUsed)
                    await _manager.DeletePartDefinitionAsync(samePart.Name);
            }
        }

        /// <summary>代码里注册、还没写进定义文档的部件，挂接前先落一条空记录。</summary>
        public async Task EnsurePartAsync(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            if (await _manager.LoadPartDefinitionAsync(name) != null) return;
            await _manager.AlterPartDefinitionAsync(name, p => p.Attachable().WithDisplayName(name));
        }

        public async Task AddPartToTypeAsync(string partName, string typeName)
        {
            var type = await _manager.LoadTypeDefinitionAsync(typeName)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException("内容类型不存在。");
            var part = await _manager.LoadPartDefinitionAsync(partName)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException($"组件 [{partName}] 不存在。");

            if (type.Parts.Any(p => string.Equals(p.Name, partName, StringComparison.OrdinalIgnoreCase)))
                return;

            var position = type.Parts.Count.ToString();
            await _manager.AlterTypeDefinitionAsync(type.Name, t => t.WithPart(part.Name, p => p.WithPosition(position)));
        }

        public async Task AddReusablePartToTypeAsync(string name, string displayName, string? description, string partName, string typeName)
        {
            name = ToSafeName(name);
            var type = await _manager.LoadTypeDefinitionAsync(typeName)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException("内容类型不存在。");
            var part = await _manager.LoadPartDefinitionAsync(partName)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException($"组件 [{partName}] 不存在。");
            if (!part.GetSettings<ContentPartSettings>().Reusable)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"组件 [{partName}] 不是可复用组件，不能用别名多挂。");
            if (type.Parts.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new ACLPlugins.Abstractions.Routing.DuplicateException("已有同名组件。");

            var position = type.Parts.Count.ToString();
            await _manager.AlterTypeDefinitionAsync(type.Name, t => t.WithPart(name, part.Name, p =>
            {
                p.WithDisplayName(displayName);
                p.WithDescription(description);
                p.WithPosition(position);
            }));
        }

        public async Task AlterTypePartAsync(string typeName, string attachmentName, ContentTypePartSettings settings)
        {
            var type = await _manager.LoadTypeDefinitionAsync(typeName)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException("内容类型不存在。");
            var attachment = type.Parts.FirstOrDefault(p => string.Equals(p.Name, attachmentName, StringComparison.OrdinalIgnoreCase))
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException("组件不存在。");

            await _manager.AlterTypeDefinitionAsync(type.Name, t =>
                t.WithPart(attachment.Name, attachment.PartDefinition.Name, p => p.WithSettings(settings)));
        }

        public async Task RemovePartFromTypeAsync(string attachmentName, string typeName)
        {
            var type = await _manager.LoadTypeDefinitionAsync(typeName);
            if (type == null) return;
            var attachment = type.Parts.FirstOrDefault(p => string.Equals(p.Name, attachmentName, StringComparison.OrdinalIgnoreCase));
            if (attachment == null) return;
            if (attachment.GetSettings<ContentSettings>().IsSystemDefined)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"组件 [{attachmentName}] 由代码挂接，不能移除。");

            await _manager.AlterTypeDefinitionAsync(type.Name, t => t.RemovePart(attachment.Name));
        }

        public async Task<ContentPartDefinition> AddPartAsync(string name, string? displayName, string? description)
        {
            name = ToSafeName(name);
            if (await _manager.LoadPartDefinitionAsync(name) != null)
                throw new ACLPlugins.Abstractions.Routing.DuplicateException($"组件 [{name}] 已存在。");

            return await _manager.AlterPartDefinitionAsync(name, p =>
            {
                p.Attachable();
                p.WithDisplayName(string.IsNullOrWhiteSpace(displayName) ? name : displayName);
                p.WithDescription(description);
            });
        }

        public async Task AlterPartAsync(string name, ContentPartSettings settings)
        {
            var part = await _manager.LoadPartDefinitionAsync(name)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException($"组件 [{name}] 不存在。");
            await _manager.AlterPartDefinitionAsync(part.Name, p => p.WithSettings(settings));
        }

        public async Task RemovePartAsync(string name)
        {
            var part = await _manager.LoadPartDefinitionAsync(name);
            if (part == null) return;
            if (part.GetSettings<ContentSettings>().IsSystemDefined)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"组件 [{name}] 由代码定义，不能删除。");

            await _manager.DeletePartDefinitionAsync(part.Name);
        }

        /// <summary>
        /// 给部件加字段。partName 同时是一个类型名时，先保证该类型挂了同名部件——管理员"给类型加字段"的语义就靠这一步落在隐式部件上。
        /// </summary>
        public async Task<ContentPartFieldDefinition> AddFieldToPartAsync(string fieldName, string displayName, string fieldTypeName, string partName)
        {
            fieldName = ToSafeName(fieldName);
            if (_options.FindFieldType(fieldTypeName) == null)
                throw new InvalidOperationException($"字段类型 [{fieldTypeName}] 未登记。");
            if (!AdminFieldTypes.Contains(fieldTypeName))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"字段类型 [{fieldTypeName}] 不支持在管理界面新增。");

            var type = await _manager.LoadTypeDefinitionAsync(partName);
            if (type != null && !type.Parts.Any(p => string.Equals(p.Name, partName, StringComparison.OrdinalIgnoreCase)))
                await _manager.AlterTypeDefinitionAsync(type.Name, t => t.WithPart(partName));

            var part = await _manager.LoadPartDefinitionAsync(partName);
            if (part != null && part.Fields.Any(f => string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase)))
                throw new ACLPlugins.Abstractions.Routing.DuplicateException($"组件 [{partName}] 上已有字段 [{fieldName}]。");

            var position = (part?.Fields.Count ?? 0).ToString();
            var altered = await _manager.AlterPartDefinitionAsync(partName, p => p.WithField(fieldName, f =>
            {
                f.OfType(fieldTypeName);
                f.WithDisplayName(string.IsNullOrWhiteSpace(displayName) ? fieldName : displayName);
                f.WithPosition(position);
            }));
            return altered.Fields.First(f => f.Name == fieldName);
        }

        /// <summary>整体替换一个字段挂接的 Settings（通用设置 + 字段类型专属设置都在里面）。</summary>
        public async Task AlterFieldAsync(string partName, string fieldName, System.Text.Json.Nodes.JsonObject settings)
        {
            var part = await _manager.LoadPartDefinitionAsync(partName)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException($"组件 [{partName}] 不存在。");
            var field = part.Fields.FirstOrDefault(f => string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase))
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException($"组件 [{partName}] 上没有字段 [{fieldName}]。");

            await _manager.AlterPartDefinitionAsync(part.Name, p => p.WithField(field.Name, f =>
            {
                f.OfType(field.FieldDefinition.Name);
                f.WithSettings(settings);
            }));
        }

        public async Task RemoveFieldFromPartAsync(string fieldName, string partName)
        {
            var part = await _manager.LoadPartDefinitionAsync(partName);
            if (part == null) return;
            var field = part.Fields.FirstOrDefault(f => string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase));
            if (field == null) return;
            if (field.GetSettings<ContentSettings>().IsSystemDefined)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"字段 [{fieldName}] 由代码定义，不能删除。");

            await _manager.AlterPartDefinitionAsync(part.Name, p => p.RemoveField(field.Name));
        }

        /// <summary>系统参数字典类型的分类，管理页靠这个分类把它们和设备、页面等类型分开。</summary>
        public const string SystemParamCategory = "系统参数";

        /// <summary>声明一个系统参数字典。选项的值是内容项编码，选项的字是内容项名称。已存在时不动。</summary>
        public async Task EnsureDictionaryAsync(string name, string displayName, string? description = null)
        {
            if (await _manager.LoadTypeDefinitionAsync(ToSafeName(name)) != null)
                return;
            await AddTypeAsync(name, displayName, settings =>
            {
                settings.Description = description;
                settings.Category = SystemParamCategory;
            });
        }

        /// <summary>字典编码 → 内容类型名。编码本身不合法时加 Dict 前缀。</summary>
        public static string TypeNameForGroup(string? groupCode)
        {
            try
            {
                return ToSafeName(groupCode);
            }
            catch (ACLPlugins.Abstractions.Routing.InvalidRequestException)
            {
                var body = new string((groupCode ?? string.Empty).Where(c => char.IsAsciiLetterOrDigit(c) || c == '_').ToArray());
                if (body.Length == 0) body = "Group";
                return ToSafeName("Dict" + body);
            }
        }

        /// <summary>规范化编码：去除前后空白，首字符大写；支持中文、英文、数字及各类业务字符。</summary>
        public static string ToSafeName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("编码不能为空。");

            var trimmed = name.Trim();
            var chars = trimmed.ToCharArray();
            chars[0] = char.ToUpperInvariant(chars[0]);
            return new string(chars);
        }
    }
}
