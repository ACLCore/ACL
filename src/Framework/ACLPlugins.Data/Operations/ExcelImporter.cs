using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations.Services;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Data.Operations;

/// <summary>
/// 通用 Excel 导入：模板列、列映射、行解析与校验的唯一实现（Preview / Import 共用）。
/// </summary>
internal static class ExcelImporter
{
    internal sealed class SheetContext<T> where T : ManagedEntity
    {
        public PageView<T>? Setting { get; init; }
        public IReadOnlyList<EntityPropertyMeta> Columns { get; init; } = Array.Empty<EntityPropertyMeta>();
        public Dictionary<string, PropertyInfo> PropInfoMap { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, (EntityPropertyMeta Meta, PropertyInfo Info)> ColumnMap { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public List<PropertyInfo> NotDupProps { get; init; } = new();
        public List<PropertyInfo[]> NotDupGroups { get; init; } = new();
    }

    internal static SheetContext<T> CreateSheetContext<T>(PageView<T>? setting) where T : ManagedEntity
    {
        // 软连接实体在各插件里各有一份类型。注册表里的那份对不上 PageView<T> 时，
        // 按实体名取页面列，列头跟随当前界面语言。
        var currentMeta = setting?.ViewMeta;
        var ownerAssembly = setting?.GetType().Assembly;
        if (currentMeta == null)
        {
            var named = PageViewLocator.FindConfigType(typeof(T).Name);
            if (named != null)
            {
                currentMeta = PageViewLocator.GetMeta(typeof(T).Name);
                ownerAssembly ??= named.Assembly;
            }
        }

        var columns = ImportColumnResolver.Resolve(currentMeta, typeof(T));
        var viewKey = !string.IsNullOrWhiteSpace(currentMeta?.ViewCode) ? currentMeta!.ViewCode : typeof(T).Name;
        var cachedRawMeta = PageViewLocator.GetMeta(viewKey, ACLPlugins.Abstractions.Localization.UiText.DefaultCulture);
        IReadOnlyList<EntityPropertyMeta> rawColumns;
        if (cachedRawMeta != null)
        {
            rawColumns = ImportColumnResolver.Resolve(cachedRawMeta, typeof(T));
        }
        else
        {
            using (ACLPlugins.Abstractions.Localization.UiText.UseCulture(ACLPlugins.Abstractions.Localization.UiText.DefaultCulture))
            {
                rawColumns = ImportColumnResolver.Resolve(currentMeta, typeof(T));
            }
        }

        var propInfoMap = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);

        var notDupAttrs = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => (Info: p, Attr: p.GetCustomAttribute<NotDuplicateAttribute>()))
            .Where(x => x.Attr != null)
            .ToList();

        ownerAssembly ??= typeof(T).Assembly;

        // 匹配列都在这条排重里时，文件内值相同就是同一条记录，后面的行覆盖前面的，不算文件内重复。
        var matchColumns = currentMeta?.ImportMatchProperties ?? new List<string>();
        bool CoversMatch(IEnumerable<PropertyInfo> unique)
            => matchColumns.Count > 0 && matchColumns.All(m => unique.Any(p => string.Equals(p.Name, m, StringComparison.OrdinalIgnoreCase)));

        return new SheetContext<T>
        {
            Setting = setting,
            Columns = columns,
            PropInfoMap = propInfoMap,
            ColumnMap = BuildColumnMap(columns, rawColumns, propInfoMap, ownerAssembly),
            NotDupProps = notDupAttrs
                .Where(x => string.IsNullOrWhiteSpace(x.Attr!.Group))
                .Where(x => !CoversMatch(new[] { x.Info }))
                .Select(x => x.Info)
                .ToList(),
            NotDupGroups = notDupAttrs
                .Where(x => !string.IsNullOrWhiteSpace(x.Attr!.Group))
                .GroupBy(x => x.Attr!.Group!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderBy(x => x.Info.MetadataToken).Select(x => x.Info).ToArray())
                .Where(group => !CoversMatch(group))
                .ToList()
        };
    }

    internal static IReadOnlyList<string> GetColumnHeaders<T>(SheetContext<T> ctx) where T : ManagedEntity
    {
        var headers = new List<string>();
        foreach (var col in ctx.Columns)
        {
            if (ImportColumnResolver.IsHardExcluded(col.PropertyName)) continue;
            if (!ctx.PropInfoMap.TryGetValue(col.PropertyName, out var pi)) continue;
            headers.Add(FormatColumnHeader(col, pi));
        }

        return headers;
    }

    internal sealed class BatchDuplicateTracker
    {
        public Dictionary<PropertyInfo, HashSet<string>> Singles { get; } = new();
        public Dictionary<string, HashSet<string>> Groups { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 解析 Excel 行并做文件内校验（必填、本批重复）。不访问数据库。
    /// </summary>
    internal static void ParseRow<T>(
        SheetContext<T> ctx,
        T entity,
        IDictionary<string, object?> row,
        BatchDuplicateTracker batchSeenValues) where T : ManagedEntity, new()
    {
        using (ManagedEntity.SuspendValidation())
        {
            ApplyRowValues(entity, row, ctx.ColumnMap);
        }

        ValidateRequiredColumns(ctx, entity, row);
        ValidateBatchDuplicates(ctx, entity, batchSeenValues);
    }

    /// <summary>
    /// 解析 Excel 行、校验并填充实体。Preview 与 Import 均调用此方法，保证行为一致。
    /// </summary>
    internal static void ParseAndValidateRow<T>(
        SheetContext<T> ctx,
        T entity,
        IDictionary<string, object?> row,
        BatchDuplicateTracker batchSeenValues,
        PageViewResolver settingResolver) where T : ManagedEntity, new()
    {
        ParseRow(ctx, entity, row, batchSeenValues);
        settingResolver.ValidateOrThrow(ctx.Setting, entity);
    }

    internal static Dictionary<string, object?> NormalizeRowData<T>(
        SheetContext<T> ctx,
        IDictionary<string, object?> row) where T : ManagedEntity
    {
        var normalized = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in row)
        {
            if (string.IsNullOrWhiteSpace(kvp.Key)) continue;

            var normKey = NormalizeColumnName(kvp.Key);
            if (!ctx.ColumnMap.TryGetValue(normKey, out var mapping))
            {
                normalized[kvp.Key] = kvp.Value;
                continue;
            }

            normalized[FormatColumnHeader(mapping.Meta, mapping.Info)] = kvp.Value;
        }

        return normalized;
    }

    internal static BatchDuplicateTracker CreateBatchDuplicateTracker<T>(SheetContext<T> ctx)
        where T : ManagedEntity
    {
        var tracker = new BatchDuplicateTracker();
        foreach (var p in ctx.NotDupProps)
            tracker.Singles[p] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in ctx.NotDupGroups)
            tracker.Groups[GroupKey(group)] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return tracker;
    }

    private static string FormatColumnHeader(EntityPropertyMeta meta, PropertyInfo pi)
    {
        var label = meta.Label ?? meta.PropertyName;
        return IsColumnRequired(meta, pi) ? label + "*" : label;
    }

    private static bool IsColumnRequired(EntityPropertyMeta meta, PropertyInfo pi)
        => meta.IsRequired || pi.GetCustomAttribute<RequiredAttribute>() != null;

    private static Dictionary<string, (EntityPropertyMeta Meta, PropertyInfo Info)> BuildColumnMap(
        IReadOnlyList<EntityPropertyMeta> columns,
        IReadOnlyList<EntityPropertyMeta> rawColumns,
        Dictionary<string, PropertyInfo> propInfoMap,
        Assembly? ownerAssembly)
    {
        var map = new Dictionary<string, (EntityPropertyMeta Meta, PropertyInfo Info)>(StringComparer.OrdinalIgnoreCase);
        var rawByProp = rawColumns.ToDictionary(c => c.PropertyName, c => c, StringComparer.OrdinalIgnoreCase);

        foreach (var col in columns)
        {
            if (ImportColumnResolver.IsHardExcluded(col.PropertyName)) continue;
            if (!propInfoMap.TryGetValue(col.PropertyName, out var pi)) continue;

            RegisterColumnAlias(map, NormalizeColumnName(col.PropertyName), col, pi);
            RegisterColumnAlias(map, NormalizeColumnName(col.Label ?? col.PropertyName), col, pi);
            RegisterColumnAlias(map, NormalizeColumnName(FormatColumnHeader(col, pi)), col, pi);

            var rawLabel = rawByProp.TryGetValue(col.PropertyName, out var rawCol)
                ? (rawCol.Label ?? col.PropertyName)
                : (col.Label ?? col.PropertyName);

            RegisterColumnAlias(map, NormalizeColumnName(rawLabel), col, pi);
            foreach (var culture in ACLPlugins.Abstractions.Localization.UiText.SupportedCultures)
            {
                var translated = ACLPlugins.Abstractions.Localization.UiText.TFor(culture, ownerAssembly, rawLabel);
                RegisterColumnAlias(map, NormalizeColumnName(translated), col, pi);
            }

            var displayAttr = pi.GetCustomAttribute<DisplayAttribute>();
            if (displayAttr?.Name != null)
            {
                RegisterColumnAlias(map, NormalizeColumnName(displayAttr.Name), col, pi);
                foreach (var culture in ACLPlugins.Abstractions.Localization.UiText.SupportedCultures)
                {
                    var translatedDisplay = ACLPlugins.Abstractions.Localization.UiText.TFor(culture, ownerAssembly, displayAttr.Name);
                    RegisterColumnAlias(map, NormalizeColumnName(translatedDisplay), col, pi);
                }
            }
        }

        return map;
    }

    private static void RegisterColumnAlias(
        Dictionary<string, (EntityPropertyMeta Meta, PropertyInfo Info)> map,
        string normalizedKey,
        EntityPropertyMeta meta,
        PropertyInfo pi)
    {
        if (string.IsNullOrEmpty(normalizedKey)) return;
        map[normalizedKey] = (meta, pi);
    }

    private static void ApplyRowValues<T>(
        T entity,
        IDictionary<string, object?> row,
        Dictionary<string, (EntityPropertyMeta Meta, PropertyInfo Info)> columnMap)
        where T : ManagedEntity
    {
        foreach (var kvp in row)
        {
            if (string.IsNullOrWhiteSpace(kvp.Key)) continue;

            var normKey = NormalizeColumnName(kvp.Key);
            if (!columnMap.TryGetValue(normKey, out var mapping)) continue;
            if (ImportColumnResolver.IsHardExcluded(mapping.Info.Name)) continue;

            if (mapping.Meta.Selection?.Storage == "collection")
            {
                ApplyCollectionSelection(entity, mapping.Meta, kvp.Value);
                continue;
            }

            var convertedVal = ConvertCellValue(kvp.Value, mapping.Info.PropertyType, mapping.Meta);
            mapping.Info.SetValue(entity, convertedVal);
        }
    }

    private static void ValidateRequiredColumns<T>(
        SheetContext<T> ctx,
        T entity,
        IDictionary<string, object?> row) where T : ManagedEntity
    {
        foreach (var col in ctx.Columns)
        {
            if (ImportColumnResolver.IsHardExcluded(col.PropertyName)) continue;
            if (!ctx.PropInfoMap.TryGetValue(col.PropertyName, out var pi)) continue;
            if (!IsColumnRequired(col, pi)) continue;

            var label = col.Label ?? col.PropertyName;
            if (!RowHasColumn(row, pi, ctx.ColumnMap))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("【{0}】列缺失，请使用下载模板并填写该列！", label);

            if (col.Selection?.Storage == "collection")
            {
                if (SplitSelectionCodes(CellRaw(row, pi, ctx.ColumnMap)).Count == 0)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("【{0}】不能为空！", label);
                continue;
            }

            var val = pi.GetValue(entity);
            if (IsEmptyValue(val))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("【{0}】不能为空！", label);
        }
    }

    /// <summary>集合选择列：单元格是一个或多个匹配值（角色所属组织可填组织编码或 *），挂成子行，不写只读列表属性。</summary>
    private static void ApplyCollectionSelection<T>(T entity, EntityPropertyMeta meta, object? raw) where T : ManagedEntity
    {
        var codes = SplitSelectionCodes(raw);
        if (codes.Count == 0) return;
        if (string.IsNullOrWhiteSpace(meta.Selection?.MatchField))
            throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("【{0}】不能从单元格导入。", meta.Label ?? meta.PropertyName);

        var listProp = ManagedPropertyRepository.Instance.GetProperties(typeof(T)).OfType<IListProperty>()
            .SingleOrDefault(p => string.Equals(p.Name, meta.PropertyName, StringComparison.OrdinalIgnoreCase) && p.IsAggregate)
            ?? throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("【{0}】不能从单元格导入。", meta.Label ?? meta.PropertyName);
        var match = ManagedPropertyRepository.Instance.GetProperties(listProp.ListEntityType)
            .FirstOrDefault(p => string.Equals(p.Name, meta.Selection.MatchField, StringComparison.OrdinalIgnoreCase))
            ?? throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("【{0}】不能从单元格导入。", meta.Label ?? meta.PropertyName);

        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(listProp.ListEntityType))!;
        foreach (var code in codes)
        {
            var child = (ManagedEntity)Activator.CreateInstance(listProp.ListEntityType)!;
            child.SetPropertyValue(match, code);
            list.Add(child);
        }
        entity.LoadPropertyValue(listProp, list);
    }

    private static List<string> SplitSelectionCodes(object? raw)
    {
        var text = raw?.ToString()?.Trim();
        if (string.IsNullOrEmpty(text)) return new List<string>();
        return text.Split(new[] { '、', ',', '，', ';', '；', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(code => code.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static object? CellRaw(
        IDictionary<string, object?> row,
        PropertyInfo pi,
        Dictionary<string, (EntityPropertyMeta Meta, PropertyInfo Info)> columnMap)
    {
        foreach (var kvp in row)
        {
            if (string.IsNullOrWhiteSpace(kvp.Key)) continue;
            if (columnMap.TryGetValue(NormalizeColumnName(kvp.Key), out var mapping) && mapping.Info.Name == pi.Name)
                return kvp.Value;
        }
        return null;
    }

    private static bool RowHasColumn(
        IDictionary<string, object?> row,
        PropertyInfo pi,
        Dictionary<string, (EntityPropertyMeta Meta, PropertyInfo Info)> columnMap)
    {
        foreach (var kvp in row)
        {
            if (string.IsNullOrWhiteSpace(kvp.Key)) continue;
            var normKey = NormalizeColumnName(kvp.Key);
            if (columnMap.TryGetValue(normKey, out var mapping)
                && string.Equals(mapping.Info.Name, pi.Name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void ValidateBatchDuplicates<T>(
        SheetContext<T> ctx,
        T entity,
        BatchDuplicateTracker batchSeenValues) where T : ManagedEntity
    {
        foreach (var pi in ctx.NotDupProps)
        {
            var val = pi.GetValue(entity)?.ToString()?.Trim();
            if (string.IsNullOrEmpty(val)) continue;

            if (!batchSeenValues.Singles[pi].Add(val))
            {
                var label = pi.GetCustomAttribute<DisplayAttribute>()?.Name ?? pi.Name;
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("【{0}】在导入文件中重复（值为 '{1}'）！", label, val);
            }
        }

        foreach (var group in ctx.NotDupGroups)
        {
            var parts = new string[group.Length];
            var empty = false;
            for (int i = 0; i < group.Length; i++)
            {
                parts[i] = group[i].GetValue(entity)?.ToString()?.Trim() ?? "";
                if (string.IsNullOrEmpty(parts[i]))
                {
                    empty = true;
                    break;
                }
            }

            if (empty) continue;

            var key = string.Join('\u001f', parts);
            if (!batchSeenValues.Groups[GroupKey(group)].Add(key))
            {
                var labels = string.Join(" + ", group.Select(p => p.GetCustomAttribute<DisplayAttribute>()?.Name ?? p.Name));
                var shown = string.Join(" / ", parts);
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("【{0}】在导入文件中重复（值为 '{1}'）！", labels, shown);
            }
        }
    }

    private static string GroupKey(PropertyInfo[] group)
        => string.Join('\u001f', Array.ConvertAll(group, p => p.Name));

    private static bool IsEmptyValue(object? val)
        => val == null || (val is string s && string.IsNullOrWhiteSpace(s));

    internal static string NormalizeColumnName(string name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        // 模板必填列后缀 * / 全角＊；也兼容用户手误写成前缀 *列名
        return name.Trim()
            .Trim('*', '＊')
            .Trim()
            .Replace("（", "(")
            .Replace("）", ")")
            .Replace("【", "[")
            .Replace("】", "]")
            .Replace(" ", "")
            .Replace("\t", "")
            .Replace("\r", "")
            .Replace("\n", "");
    }

    private static object? ConvertCellValue(object? rawVal, Type targetType, EntityPropertyMeta meta)
    {
        if (rawVal == null || rawVal == DBNull.Value) return null;
        var str = rawVal.ToString()?.Trim();
        if (string.IsNullOrEmpty(str)) return null;

        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (underlying == typeof(string)) return str;

        if (underlying == typeof(bool))
        {
            if (str == "1" || str == "是" || str.Equals("Y", StringComparison.OrdinalIgnoreCase)
                || str.Equals("YES", StringComparison.OrdinalIgnoreCase)
                || str.Equals("TRUE", StringComparison.OrdinalIgnoreCase)
                || str.Equals("T", StringComparison.OrdinalIgnoreCase)
                || str.Equals("ENABLED", StringComparison.OrdinalIgnoreCase)
                || str == "启用" || str == "开启" || str == "对" || str == "√"
                || str.Equals("V", StringComparison.OrdinalIgnoreCase))
                return true;

            if (str == "0" || str == "否" || str.Equals("N", StringComparison.OrdinalIgnoreCase)
                || str.Equals("NO", StringComparison.OrdinalIgnoreCase)
                || str.Equals("FALSE", StringComparison.OrdinalIgnoreCase)
                || str.Equals("F", StringComparison.OrdinalIgnoreCase)
                || str.Equals("DISABLED", StringComparison.OrdinalIgnoreCase)
                || str == "停用" || str == "关闭" || str == "错" || str == "×"
                || str.Equals("X", StringComparison.OrdinalIgnoreCase))
                return false;

            if (bool.TryParse(str, out var b)) return b;
            throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("无法识别的布尔值: {0}", str);
        }

        if (underlying.IsEnum)
        {
            if (meta.EnumOptions?.Count > 0)
            {
                var opt = meta.EnumOptions.FirstOrDefault(o =>
                    string.Equals(o.Label, str, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(o.Key, str, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(o.RawValue?.ToString(), str, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(o.Value.ToString(), str, StringComparison.OrdinalIgnoreCase));
                if (opt != null)
                    return Enum.ToObject(underlying, opt.Value);
            }

            foreach (var rawOpt in ACLPlugins.Abstractions.Extensions.EnumHelper.GetOptionsRaw(underlying))
            {
                if (string.Equals(rawOpt.Label, str, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(rawOpt.Key, str, StringComparison.OrdinalIgnoreCase))
                {
                    return Enum.ToObject(underlying, rawOpt.Value);
                }

                foreach (var culture in ACLPlugins.Abstractions.Localization.UiText.SupportedCultures)
                {
                    var translated = ACLPlugins.Abstractions.Localization.UiText.TFor(culture, underlying.Assembly, rawOpt.Label);
                    if (string.Equals(translated, str, StringComparison.OrdinalIgnoreCase))
                    {
                        return Enum.ToObject(underlying, rawOpt.Value);
                    }
                }
            }

            if (Enum.TryParse(underlying, str, ignoreCase: true, out var enumVal))
                return enumVal;

            if (int.TryParse(str, out var intVal) && Enum.IsDefined(underlying, intVal))
                return Enum.ToObject(underlying, intVal);

            throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("无法识别的枚举值: {0}", str);
        }

        if (underlying == typeof(int)) return Convert.ToInt32(str);
        if (underlying == typeof(long)) return Convert.ToInt64(str);
        if (underlying == typeof(double)) return Convert.ToDouble(str);
        if (underlying == typeof(decimal)) return Convert.ToDecimal(str);
        if (underlying == typeof(float)) return Convert.ToSingle(str);
        if (underlying == typeof(DateTime)) return Convert.ToDateTime(str);
        if (underlying == typeof(Guid)) return Guid.Parse(str);

        return Convert.ChangeType(str, underlying);
    }
}
