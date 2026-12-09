using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace ACLPlugins.Abstractions.Localization;

public static class UiText
{
    public const string DefaultCulture = "zh-CN";

    public static IReadOnlyList<string> SupportedCultures { get; } = new[] { "zh-CN", "en-US" };

    private static IUiTextResolver? _resolver;

    public static void Configure(IUiTextResolver? resolver)
    {
        _resolver = resolver;
    }

    public static string T(string msgid)
        => T((Assembly?)null, msgid);

    public static string T(string msgid, params object?[] args)
        => T(null, msgid, args);

    public static string T(Assembly? owner, string msgid)
        => TFor(CultureInfo.CurrentUICulture.Name, owner, msgid);

    public static string T(Assembly? owner, string msgid, params object?[] args)
    {
        if (string.IsNullOrEmpty(msgid)) return string.Empty;

        var template = TFor(CultureInfo.CurrentUICulture.Name, owner, msgid);
        if (args == null || args.Length == 0) return template;

        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    public static string TFor(string culture, Assembly? owner, string msgid)
    {
        if (string.IsNullOrEmpty(msgid)) return string.Empty;
        if (string.IsNullOrWhiteSpace(culture) ||
            string.Equals(culture, DefaultCulture, StringComparison.OrdinalIgnoreCase))
        {
            return msgid;
        }

        var resolver = _resolver;
        if (resolver != null && resolver.TryTranslate(culture, owner, msgid, out var translated) && !string.IsNullOrEmpty(translated))
        {
            return translated;
        }

        return msgid;
    }

    public static IDisposable UseCulture(string culture)
    {
        var target = string.IsNullOrWhiteSpace(culture) ? DefaultCulture : culture;
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(target);
        return new CultureScope(previous);
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _previous;
        private bool _disposed;

        public CultureScope(CultureInfo previous) => _previous = previous;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CultureInfo.CurrentUICulture = _previous;
        }
    }
}
