using System.Text.Json;

namespace ACLPlugins.Core.CodeRule
{
    public sealed class FixedTextOptions
    {
        public string Text { get; init; } = "";

        public static FixedTextOptions Parse(string? parameters)
        {
            using var json = JsonDocument.Parse(string.IsNullOrEmpty(parameters) ? "{}" : parameters);
            if (json.RootElement.TryGetProperty("Text", out var textProp) && textProp.ValueKind != JsonValueKind.Null)
                return new FixedTextOptions { Text = textProp.GetString() ?? "" };
            return new FixedTextOptions();
        }
    }

    public sealed class TimeOptions
    {
        public string Format { get; init; } = "yyyyMMdd";

        public static TimeOptions Parse(string? parameters)
        {
            using var json = JsonDocument.Parse(string.IsNullOrEmpty(parameters) ? "{}" : parameters);
            var format = "yyyyMMdd";
            if (json.RootElement.TryGetProperty("Format", out var fmtProp) && fmtProp.ValueKind != JsonValueKind.Null)
                format = fmtProp.GetString() ?? "yyyyMMdd";
            return new TimeOptions { Format = format };
        }
    }

    public sealed class SequenceOptions
    {
        public int Length { get; init; } = 4;
        public string ResetPolicy { get; init; } = "Daily";
        public int StartValue { get; init; } = 1;
        public int Step { get; init; } = 1;

        public static SequenceOptions Parse(string? parameters)
        {
            using var json = JsonDocument.Parse(string.IsNullOrEmpty(parameters) ? "{}" : parameters);
            var length = 4;
            var resetPolicy = "Daily";
            var startValue = 1;
            var step = 1;

            if (json.RootElement.TryGetProperty("Length", out var lenProp) && lenProp.TryGetInt32(out var parsedLen))
                length = parsedLen;
            if (json.RootElement.TryGetProperty("ResetPolicy", out var rpProp))
                resetPolicy = rpProp.GetString() ?? "Daily";
            if (json.RootElement.TryGetProperty("StartValue", out var startProp) && startProp.TryGetInt32(out var parsedStart))
                startValue = parsedStart;
            if (json.RootElement.TryGetProperty("Step", out var stepProp) && stepProp.TryGetInt32(out var parsedStep))
                step = parsedStep;

            return new SequenceOptions
            {
                Length = length,
                ResetPolicy = resetPolicy,
                StartValue = startValue,
                Step = step
            };
        }
    }
}
