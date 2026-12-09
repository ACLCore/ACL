using ACL.SharedEntities;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Core.Foundation.Content.Models;

namespace ACLPlugins.Core.Foundation.Content.Services
{
    /// <summary>
    /// 模型定义页的只读目录。树和表格的拼法从原来的 Blazor 页搬过来，增删改仍由 ContentDefinitionService 做。
    /// </summary>
    public sealed class ContentDefinitionCatalog
    {
        private const string Ungrouped = "未分组";

        private readonly IContentDefinitionManager _manager;
        private readonly IContentDefinitionStore _store;
        private readonly ContentDefinitionService _definitions;

        public ContentDefinitionCatalog(
            IContentDefinitionManager manager,
            IContentDefinitionStore store,
            ContentDefinitionService definitions)
        {
            _manager = manager;
            _store = store;
            _definitions = definitions;
        }

        public async Task<ContentDefinitionCatalogView> BuildAsync()
        {
            var types = (await _manager.ListTypeDefinitionsAsync()).OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
            var groups = await _store.ListGroupsAsync();
            var rows = types.Select(t => ToRow(t, groups)).ToList();

            var nodes = new List<ContentNavNode>();
            // 预先建立每个分组直接关联的模型数字典
            var directCounts = groups.ToDictionary(
                g => g.Code,
                g => types.Count(t => string.Equals(GroupCodeOf(t), g.Code, StringComparison.Ordinal)),
                StringComparer.Ordinal);

            // 递归汇总当前组及其所有子组的模型总数
            int CountSubtree(string groupCode)
            {
                var sum = directCounts.TryGetValue(groupCode, out var d) ? d : 0;
                foreach (var child in groups.Where(g => string.Equals(g.ParentCode, groupCode, StringComparison.Ordinal)))
                {
                    sum += CountSubtree(child.Code);
                }
                return sum;
            }

            foreach (var group in groups)
            {
                var direct = directCounts.TryGetValue(group.Code, out var d) ? d : 0;
                var total = CountSubtree(group.Code);
                var children = groups.Count(g => string.Equals(g.ParentCode, group.Code, StringComparison.Ordinal));
                nodes.Add(new ContentNavNode
                {
                    Key = GroupKey(group.Code),
                    ParentKey = string.IsNullOrEmpty(group.ParentCode) ? null : GroupKey(group.ParentCode),
                    Title = string.IsNullOrWhiteSpace(group.Name) ? group.Code : group.Name,
                    Code = group.Code,
                    ParentCode = group.ParentCode ?? "",
                    Badge = total.ToString(),
                    Order = group.Sort,
                    Kind = "group",
                    AlwaysVisible = total == 0 && children == 0
                });
            }

            var loose = types.Count(t => GroupCodeOf(t).Length == 0);
            if (loose > 0)
            {
                nodes.Add(new ContentNavNode
                {
                    Key = GroupKey(""),
                    Title = Ungrouped,
                    Badge = loose.ToString(),
                    Order = 10_000,
                    Kind = "group"
                });
            }

            var order = 0;
            foreach (var type in types)
            {
                var groupCode = GroupCodeOf(type);
                var settings = type.GetSettings<ContentTypeSettings>();
                var common = type.GetSettings<ContentSettings>();
                nodes.Add(new ContentNavNode
                {
                    Key = "type:" + type.Name,
                    ParentKey = groupCode.Length == 0 ? (loose > 0 ? GroupKey("") : null) : GroupKey(groupCode),
                    Title = string.IsNullOrWhiteSpace(type.DisplayName) ? type.Name : type.DisplayName,
                    Code = type.Name,
                    Badge = "",
                    Order = order++,
                    Kind = "type",
                    TypeName = type.Name,
                    IsSystem = common?.IsSystemDefined == true
                });
            }

            return new ContentDefinitionCatalogView
            {
                TypeCount = types.Count,
                SystemParamCategory = ContentDefinitionService.SystemParamCategory,
                Nodes = nodes,
                Types = rows,
                FieldTypeOptions = _definitions.GetFieldTypeNames()
                    .Select(n => new ContentFieldTypeOption { Value = n, Label = ContentFieldEdit.FieldTypeLabel(n) })
                    .ToList(),
                GroupOptions = await GroupOptionsAsync()
            };
        }

        public async Task<List<FieldRow>> FieldsAsync(string typeName)
        {
            var type = await _manager.GetTypeDefinitionAsync(typeName);
            return type == null ? new List<FieldRow>() : FieldsOf(type);
        }

        public async Task<List<ContentGroupOption>> GroupOptionsAsync()
        {
            var list = new List<ContentGroupOption>
            {
                new() { Key = "", Label = "(无分组 / 根目录)", Category = null, Group = null }
            };
            foreach (var g in (await _store.ListGroupsAsync()).OrderBy(g => g.Sort))
            {
                if (string.Equals(g.ParentCode, ContentDefinitionService.SystemParamCategory, StringComparison.Ordinal))
                {
                    list.Add(new ContentGroupOption
                    {
                        Key = $"sysparam:{g.Code}",
                        Label = $"系统参数 / {(string.IsNullOrWhiteSpace(g.Name) ? g.Code : g.Name)}",
                        Category = ContentDefinitionService.SystemParamCategory,
                        Group = g.Code
                    });
                }
                else if (string.Equals(g.Code, ContentDefinitionService.SystemParamCategory, StringComparison.Ordinal))
                {
                    list.Add(new ContentGroupOption
                    {
                        Key = "sysparam:root",
                        Label = "系统参数 (根)",
                        Category = ContentDefinitionService.SystemParamCategory,
                        Group = null
                    });
                }
                else
                {
                    list.Add(new ContentGroupOption
                    {
                        Key = $"group:{g.Code}",
                        Label = string.IsNullOrWhiteSpace(g.Name) ? g.Code : g.Name,
                        Category = g.Code,
                        Group = null
                    });
                }
            }

            return list;
        }

        public async Task<List<ContentGroupOption>> ParentGroupOptionsAsync()
        {
            var list = new List<ContentGroupOption>
            {
                new() { Key = "", Label = "(顶级分组 / 根目录)", Category = null, Group = null }
            };
            var groups = (await _store.ListGroupsAsync()).Where(g => string.IsNullOrEmpty(g.ParentCode)).OrderBy(g => g.Sort);
            foreach (var g in groups)
            {
                list.Add(new ContentGroupOption
                {
                    Key = g.Code,
                    Label = string.IsNullOrWhiteSpace(g.Name) ? g.Code : g.Name,
                    Category = g.Code
                });
            }

            return list;
        }

        private static TypeOverviewRow ToRow(ContentTypeDefinition type, IReadOnlyList<ContentGroupRecord> groups)
        {
            var settings = type.GetSettings<ContentTypeSettings>();
            var common = type.GetSettings<ContentSettings>();
            return new TypeOverviewRow
            {
                Key = type.Name,
                Name = type.Name,
                DisplayName = string.IsNullOrWhiteSpace(type.DisplayName) ? type.Name : type.DisplayName,
                FieldsCount = type.Parts.Sum(p => p.PartDefinition?.Fields.Count ?? 0),
                CategoryPath = FormatCategoryPath(settings?.Category, settings?.Group, groups),
                Description = settings?.Description ?? "",
                Creatable = settings?.Creatable ?? true,
                Listable = settings?.Listable ?? true,
                Category = settings?.Category ?? "",
                Group = settings?.Group ?? "",
                GroupKey = SelectionKey(settings?.Category, settings?.Group),
                IsSystem = common?.IsSystemDefined == true
            };
        }

        private static string FormatCategoryPath(string? category, string? group, IReadOnlyList<ContentGroupRecord> groups)
        {
            if (string.Equals(category, ContentDefinitionService.SystemParamCategory, StringComparison.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(group)) return "系统参数";
                var sub = groups.FirstOrDefault(g => g.Code == group)?.Name ?? group;
                return $"系统参数 / {sub}";
            }

            if (string.IsNullOrWhiteSpace(category)) return Ungrouped;
            return groups.FirstOrDefault(g => g.Code == category)?.Name ?? category;
        }

        private static string GroupCodeOf(ContentTypeDefinition type)
        {
            var settings = type.GetSettings<ContentTypeSettings>();
            if (string.Equals(settings?.Category, ContentDefinitionService.SystemParamCategory, StringComparison.Ordinal))
                return string.IsNullOrWhiteSpace(settings?.Group) ? ContentDefinitionService.SystemParamCategory : settings.Group.Trim();
            return string.IsNullOrWhiteSpace(settings?.Category) ? "" : settings.Category.Trim();
        }

        private static string GroupKey(string category) => "group:" + category;

        /// <summary>与 GroupOptionsAsync 的 Key 一致，行内「所属目录」下拉用这个值。</summary>
        private static string SelectionKey(string? category, string? group)
        {
            if (string.IsNullOrWhiteSpace(category)) return "";
            if (string.Equals(category, ContentDefinitionService.SystemParamCategory, StringComparison.Ordinal))
                return string.IsNullOrWhiteSpace(group) ? "sysparam:root" : "sysparam:" + group.Trim();
            return "group:" + category.Trim();
        }

        private static List<FieldRow> FieldsOf(ContentTypeDefinition type)
        {
            var rows = new List<FieldRow>();
            foreach (var attached in type.Parts)
            {
                var own = string.Equals(attached.Name, type.Name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(attached.PartDefinition.Name, type.Name, StringComparison.OrdinalIgnoreCase);
                var component = own
                    ? "基础模型"
                    : attached.GetSettings<ContentTypePartSettings>()?.DisplayName
                        ?? attached.PartDefinition.GetSettings<ContentPartSettings>()?.DisplayName
                        ?? attached.Name;
                foreach (var field in attached.PartDefinition.Fields)
                {
                    var s = field.GetSettings<ContentPartFieldSettings>();
                    var typeName = field.FieldDefinition.Name;
                    var reserved = field.Name.Equals("Code", StringComparison.OrdinalIgnoreCase)
                        || field.Name.Equals("Name", StringComparison.OrdinalIgnoreCase)
                        || field.Name.Equals("Id", StringComparison.OrdinalIgnoreCase)
                        || field.Name.Equals("OrgId", StringComparison.OrdinalIgnoreCase)
                        || field.Name.Equals("EnterpriseId", StringComparison.OrdinalIgnoreCase);
                    rows.Add(new FieldRow
                    {
                        Key = attached.PartDefinition.Name + "." + field.Name,
                        Name = field.Name,
                        DisplayName = s?.DisplayName ?? field.Name,
                        FieldType = ContentFieldEdit.FieldTypeLabel(typeName),
                        FieldTypeName = typeName,
                        Required = s?.Required == true,
                        RequiredText = s?.Required == true ? "是" : "",
                        DefaultValue = s?.DefaultValue ?? "",
                        Component = component,
                        Description = s?.Description ?? s?.Hint ?? "",
                        PartName = attached.PartDefinition.Name,
                        IsReserved = reserved
                    });
                }
            }

            rows.Sort((a, b) =>
            {
                var isOwnA = a.Component == "基础模型";
                var isOwnB = b.Component == "基础模型";
                if (isOwnA != isOwnB) return isOwnA ? -1 : 1;
                var rankA = a.Name.Equals("Code", StringComparison.OrdinalIgnoreCase) ? 0 : a.Name.Equals("Name", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
                var rankB = b.Name.Equals("Code", StringComparison.OrdinalIgnoreCase) ? 0 : b.Name.Equals("Name", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
                if (rankA != rankB) return rankA.CompareTo(rankB);
                return 0;
            });
            return rows;
        }
    }
}
