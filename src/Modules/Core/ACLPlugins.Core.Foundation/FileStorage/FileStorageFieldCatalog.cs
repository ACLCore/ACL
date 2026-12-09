using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    public static class FileStorageFieldCatalog
    {
        public static List<CodeRuleParamSpec> Build(IEnumerable<IFileStorageProvider> providers)
        {
            var ordered = providers
                .GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(p => p.Order)
                .ThenBy(p => p.Label, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var specs = new List<CodeRuleParamSpec>
            {
                new()
                {
                    Key = nameof(FileStorageOptions.Provider),
                    RowField = "provider",
                    Label = "存储提供者",
                    Editor = "select",
                    DefaultValue = "Local",
                    Options = ordered.Select(p => new EnumOption
                    {
                        Key = p.Key,
                        Label = p.Label,
                        RawValue = p.Key
                    }).ToList()
                },
                new()
                {
                    Key = "MaxSizeMB",
                    RowField = "maxSizeMB",
                    Label = "单文件上限 (MB)",
                    Editor = "number",
                    Min = 1,
                    DefaultValue = (FileStorageOptions.DefaultMaxBytes / (1024 * 1024)).ToString()
                },
                new()
                {
                    Key = nameof(FileStorageOptions.SignedUrlTtlSeconds),
                    RowField = "signedUrlTtlSeconds",
                    Label = "限时访问链接有效期 (秒)",
                    Editor = "number",
                    Min = 1,
                    Max = 86400,
                    DefaultValue = "300"
                },
                new()
                {
                    Key = nameof(FileStorageOptions.AllowedExtensions),
                    RowField = "allowedExtensions",
                    Label = "允许上传后缀（逗号分隔，留空不限）",
                    Editor = "text",
                    DefaultValue = ""
                }
            };

            foreach (var provider in ordered)
            {
                foreach (var field in provider.Fields)
                {
                    if (string.IsNullOrWhiteSpace(field.Key)
                        || field.Key.Equals(nameof(FileStorageOptions.Provider), StringComparison.OrdinalIgnoreCase)
                        || field.Key.Equals(nameof(FileStorageOptions.MaxBytes), StringComparison.OrdinalIgnoreCase))
                        continue;

                    var existing = specs.FirstOrDefault(s => s.Key.Equals(field.Key, StringComparison.OrdinalIgnoreCase));
                    if (existing != null)
                    {
                        existing.VisibleWhenValues = (existing.VisibleWhenValues ?? [])
                            .Append(provider.Key)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToArray();
                        continue;
                    }

                    var editor = string.IsNullOrWhiteSpace(field.Editor) ? "text" : field.Editor;
                    var spec = new CodeRuleParamSpec
                    {
                        Key = field.Key,
                        RowField = char.ToLowerInvariant(field.Key[0]) + field.Key[1..],
                        Label = string.IsNullOrWhiteSpace(field.Label) ? field.Key : field.Label,
                        Editor = editor.Equals("bool", StringComparison.OrdinalIgnoreCase) ? "select" : editor,
                        DefaultValue = field.DefaultValue,
                        VisibleWhenField = "provider",
                        VisibleWhenValues = [provider.Key]
                    };
                    if (editor.Equals("bool", StringComparison.OrdinalIgnoreCase))
                    {
                        spec.Options =
                        [
                            new EnumOption { Key = "true", Label = "是", RawValue = true },
                            new EnumOption { Key = "false", Label = "否", RawValue = false }
                        ];
                    }
                    specs.Add(spec);
                }
            }

            return specs;
        }
    }
}
