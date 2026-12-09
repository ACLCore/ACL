using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
namespace ACLPlugins.UI.Definition.DataSources;

public sealed record DataSourceParameter(string Name,string Type,bool Required);

public sealed class ParameterBuilder
{
    private readonly Dictionary<string, (Type Type, bool Required)> definitions = new(StringComparer.Ordinal);
    public IReadOnlyList<DataSourceParameter> Describe() => definitions.Select(pair => new DataSourceParameter(pair.Key,pair.Value.Type.Name,pair.Value.Required)).ToArray();
    public ParameterBuilder Required<T>(string name) => Add<T>(name, true);
    public ParameterBuilder Optional<T>(string name) => Add<T>(name, false);
    private ParameterBuilder Add<T>(string name, bool required)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        if (!type.IsEnum && type != typeof(string) && type != typeof(long) && type != typeof(int) && type != typeof(bool) && type != typeof(decimal) && type != typeof(Guid))
            throw new ArgumentException($"Unsupported parameter type: {type.Name}.");
        if (!definitions.TryAdd(name, (type, required))) throw new ArgumentException($"Duplicate parameter: {name}.");
        return this;
    }
    public ValidatedParameters Validate(IReadOnlyDictionary<string, JsonElement> input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var name in input.Keys)
            if (!definitions.ContainsKey(name)) throw new ArgumentException($"Unknown parameter: {name}.");
        foreach (var (name, definition) in definitions)
        {
            if (!input.TryGetValue(name, out var json) || json.ValueKind == JsonValueKind.Null)
            {
                if (definition.Required) throw new ArgumentException($"Required parameter: {name}.");
                continue;
            }
            try {
                var value=ConvertValue(json,definition.Type);
                if(definition.Required && value is string text && string.IsNullOrWhiteSpace(text))throw new FormatException();
                values.Add(name,value);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException or JsonException)
            { throw new ArgumentException($"Invalid parameter: {name}.", ex); }
        }
        return new ValidatedParameters(values,definitions.ToDictionary(pair=>pair.Key,pair=>pair.Value.Type,StringComparer.Ordinal));
    }
    private static object ConvertValue(JsonElement value, Type type)
    {
        if (type.IsEnum)
        {
            if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) throw new FormatException();
            var name = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
            if (!Enum.TryParse(type, name, true, out var parsed) || !Enum.IsDefined(type, parsed!)) throw new FormatException();
            return parsed!;
        }
        if (type == typeof(string))
        {
            var text = value.GetString() ?? throw new FormatException();
            if (text.Length > 2048) throw new FormatException();
            return text;
        }
        if (type == typeof(bool)) return value.GetBoolean();
        if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) throw new FormatException();
        var raw = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        if (type == typeof(long)) return long.Parse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        if (type == typeof(int)) return int.Parse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        if (type == typeof(decimal)) return decimal.Parse(raw, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (type == typeof(Guid)) return Guid.Parse(raw);
        throw new FormatException();
    }
}

public sealed class ValidatedParameters
{
    private readonly IReadOnlyDictionary<string, object> values;
    private readonly IReadOnlyDictionary<string, Type> types;
    internal ValidatedParameters(Dictionary<string, object> values, Dictionary<string,Type> types)
    {
        this.values = new ReadOnlyDictionary<string, object>(values);
        this.types = new ReadOnlyDictionary<string, Type>(types);
    }
    public bool TryGet<T>(string name, out T value)
    {
        if (!types.TryGetValue(name,out var expected)) throw new InvalidOperationException($"Undeclared parameter: {name}.");
        if (expected != (Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T))) throw new InvalidOperationException($"Parameter type mismatch: {name}.");
        if (!values.TryGetValue(name, out var stored)) { value = default!; return false; }
        if (stored is not T typed) throw new InvalidOperationException($"Parameter type mismatch: {name}.");
        value = typed; return true;
    }
    public T Require<T>(string name) => TryGet<T>(name, out var value)
        ? value : throw new ArgumentException($"Required parameter: {name}.");
}
