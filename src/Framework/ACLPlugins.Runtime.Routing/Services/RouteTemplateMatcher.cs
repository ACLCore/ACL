using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ACLPlugins.Runtime.Routing.Services
{
    /// <summary>
    /// 负责带参数路由（如 {id:long}、{order-id}）的正则匹配和路径参数解码。
    /// </summary>
    internal sealed class RouteTemplateMatcher
    {
        private sealed record CompiledEntry(Regex Pattern, string[] ParameterNames, int Specificity);

        private readonly ConcurrentDictionary<string, CompiledEntry> _entries = new(StringComparer.Ordinal);

        public static bool IsTemplate(string path)
            => !string.IsNullOrEmpty(path) && path.Contains('{');

        public bool TryMatch(string template, string path, out Match? match, out string[]? parameterNames, out int specificity)
        {
            match = null;
            parameterNames = null;
            specificity = 0;

            if (!IsTemplate(template)) return false;

            var entry = _entries.GetOrAdd(template, CompileTemplate);
            var m = entry.Pattern.Match(path);
            if (!m.Success) return false;

            match = m;
            parameterNames = entry.ParameterNames;
            specificity = entry.Specificity;
            return true;
        }

        public IReadOnlyDictionary<string, string> ExtractParameters(Match match, string[] parameterNames)
        {
            var dict = new Dictionary<string, string>(parameterNames.Length, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < parameterNames.Length; i++)
            {
                var group = match.Groups[i + 1];
                if (group.Success)
                {
                    dict[parameterNames[i]] = SafeUnescape(group.Value);
                }
            }
            return dict;
        }

        public IReadOnlyDictionary<string, string> ExtractParameters(string template, string rawUriPath)
        {
            var preservedPath = TrimPathPreserveCase(rawUriPath);
            if (!TryMatch(template, preservedPath, out var match, out var names, out _) || match == null || names == null)
                return System.Collections.ObjectModel.ReadOnlyDictionary<string, string>.Empty;

            return ExtractParameters(match, names);
        }

        public void Remove(string template)
        {
            if (!string.IsNullOrEmpty(template))
                _entries.TryRemove(template, out _);
        }

        public static string TrimPathPreserveCase(string path)
        {
            if (string.IsNullOrEmpty(path)) return "/";
            var qIndex = path.IndexOf('?');
            var pathOnly = qIndex >= 0 ? path[..qIndex] : path;
            if (!pathOnly.StartsWith('/')) pathOnly = "/" + pathOnly;
            if (pathOnly.Length > 1 && pathOnly.EndsWith('/')) pathOnly = pathOnly.TrimEnd('/');
            return pathOnly;
        }

        private static string SafeUnescape(string rawValue)
        {
            if (string.IsNullOrEmpty(rawValue) || !rawValue.Contains('%'))
                return rawValue;

            try
            {
                return Uri.UnescapeDataString(rawValue);
            }
            catch (UriFormatException)
            {
                return rawValue;
            }
        }

        private static CompiledEntry CompileTemplate(string template)
        {
            var names = new List<string>();
            var pattern = new StringBuilder("^");
            var idx = 0;

            while (idx < template.Length)
            {
                var open = template.IndexOf('{', idx);
                if (open < 0)
                {
                    pattern.Append(Regex.Escape(template[idx..]));
                    break;
                }

                if (open > idx)
                {
                    pattern.Append(Regex.Escape(template[idx..open]));
                }

                var close = template.IndexOf('}', open + 1);
                if (close < 0)
                {
                    pattern.Append(Regex.Escape(template[open..]));
                    break;
                }

                var token = template[(open + 1)..close];
                var colon = token.IndexOf(':');
                var paramName = (colon >= 0 ? token[..colon] : token).Trim();
                names.Add(paramName);
                pattern.Append("([^/]+)");
                idx = close + 1;
            }

            pattern.Append('$');

            var score = 0;
            foreach (var segment in template.Split('/', StringSplitOptions.RemoveEmptyEntries))
                score += segment.StartsWith('{') ? 1 : 8;

            return new CompiledEntry(
                new Regex(pattern.ToString(), RegexOptions.IgnoreCase | RegexOptions.Compiled),
                names.ToArray(),
                score);
        }
    }
}
