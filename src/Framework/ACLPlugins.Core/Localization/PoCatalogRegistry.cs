using System;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Reflection;
using Karambolo.PO;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Core.Localization;

public sealed class PoCatalogRegistry : IUiTextResolver, PluginTypeCaches.IResettable
{
    private readonly ILogger<PoCatalogRegistry>? _logger;
    private readonly object _gate = new();

    private string? _hostLocalizationDir;
    private readonly List<(string PluginId, string AssemblyName, string LocalizationDir)> _plugins = new();
    private readonly Dictionary<string, string> _assemblyToPluginId = new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<(string Culture, string PluginKey), MergedCatalog> _mergedCache = new();
    private readonly ConcurrentDictionary<(string Culture, string MsgId), byte> _loggedMissing = new();

    public PoCatalogRegistry(ILogger<PoCatalogRegistry>? logger = null)
    {
        _logger = logger;
        PluginTypeCaches.Register(this);
    }

    void PluginTypeCaches.IResettable.Reset() => ClearPlugins();

    public void RegisterHost(string localizationDirectory)
    {
        if (string.IsNullOrWhiteSpace(localizationDirectory)) return;

        lock (_gate)
        {
            _hostLocalizationDir = localizationDirectory;
            _mergedCache.Clear();
        }
    }

    public void RegisterPlugin(string pluginId, string assemblyName, string localizationDirectory)
    {
        if (string.IsNullOrWhiteSpace(pluginId) || string.IsNullOrWhiteSpace(localizationDirectory)) return;

        lock (_gate)
        {
            _plugins.RemoveAll(p => string.Equals(p.PluginId, pluginId, StringComparison.OrdinalIgnoreCase));
            _plugins.Add((pluginId, assemblyName, localizationDirectory));
            if (!string.IsNullOrWhiteSpace(assemblyName))
            {
                _assemblyToPluginId[assemblyName] = pluginId;
                var shortName = assemblyName.StartsWith("ACLPlugins.", StringComparison.OrdinalIgnoreCase)
                    ? assemblyName["ACLPlugins.".Length..]
                    : assemblyName;
                _assemblyToPluginId[shortName] = pluginId;
            }
            _assemblyToPluginId[pluginId] = pluginId;
            _mergedCache.Clear();
        }
    }

    public bool RegisterAssembly(Assembly assembly, string? pluginId = null)
    {
        if (assembly == null || assembly.IsDynamic) return false;
        var asmName = assembly.GetName().Name;
        var location = assembly.Location;
        if (string.IsNullOrWhiteSpace(asmName) || string.IsNullOrWhiteSpace(location)) return false;

        var asmDir = Path.GetDirectoryName(location);
        if (string.IsNullOrWhiteSpace(asmDir)) return false;

        var candidateByAsm = Path.Combine(asmDir, "Localization", asmName);
        var candidateFlat = Path.Combine(asmDir, "Localization");
        var resolvedDir = Directory.Exists(candidateByAsm)
            ? candidateByAsm
            : Directory.Exists(candidateFlat)
                ? candidateFlat
                : null;

        if (resolvedDir == null) return false;

        if (string.Equals(asmName, "ACLPlugins.Host", StringComparison.OrdinalIgnoreCase))
        {
            RegisterHost(resolvedDir);
            return true;
        }

        var id = string.IsNullOrWhiteSpace(pluginId) ? asmName : pluginId;
        RegisterPlugin(id, asmName, resolvedDir);
        return true;
    }

    public void DiscoverLoadedAssemblies(string? contentRootPath = null)
    {
        if (!string.IsNullOrWhiteSpace(contentRootPath))
        {
            var hostDir = Path.Combine(contentRootPath, "Localization");
            if (Directory.Exists(hostDir))
            {
                RegisterHost(hostDir);
            }
        }

        var baseHostByAsm = Path.Combine(AppContext.BaseDirectory, "Localization", "ACLPlugins.Host");
        var baseHostFlat = Path.Combine(AppContext.BaseDirectory, "Localization");
        if (Directory.Exists(baseHostByAsm))
        {
            RegisterHost(baseHostByAsm);
        }
        else if (Directory.Exists(baseHostFlat) && File.Exists(Path.Combine(baseHostFlat, "en-US.po")))
        {
            RegisterHost(baseHostFlat);
        }

        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (asm.IsDynamic) continue;
            var name = asm.GetName().Name;
            if (string.IsNullOrWhiteSpace(name) || !name.StartsWith("ACLPlugins.", StringComparison.OrdinalIgnoreCase))
                continue;
            RegisterAssembly(asm);
        }
    }

    public void Unregister(string pluginId)
    {
        if (string.IsNullOrWhiteSpace(pluginId)) return;

        lock (_gate)
        {
            _plugins.RemoveAll(p => string.Equals(p.PluginId, pluginId, StringComparison.OrdinalIgnoreCase));
            var toRemove = new List<string>();
            foreach (var kv in _assemblyToPluginId)
            {
                if (string.Equals(kv.Value, pluginId, StringComparison.OrdinalIgnoreCase))
                    toRemove.Add(kv.Key);
            }
            foreach (var k in toRemove)
                _assemblyToPluginId.Remove(k);
            _mergedCache.Clear();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _hostLocalizationDir = null;
            _plugins.Clear();
            _assemblyToPluginId.Clear();
            _mergedCache.Clear();
            _loggedMissing.Clear();
        }
    }

    public void ClearPlugins()
    {
        lock (_gate)
        {
            _plugins.Clear();
            _assemblyToPluginId.Clear();
            _mergedCache.Clear();
            _loggedMissing.Clear();
        }
    }

    public bool TryTranslate(string culture, Assembly? owner, string msgid, out string text)
    {
        if (string.IsNullOrEmpty(msgid) ||
            string.IsNullOrWhiteSpace(culture) ||
            string.Equals(culture, UiText.DefaultCulture, StringComparison.OrdinalIgnoreCase))
        {
            text = msgid;
            return false;
        }

        var pluginKey = ResolvePluginKey(owner);
        var catalog = GetMergedCatalog(culture, pluginKey);
        if (catalog.Entries.TryGetValue(msgid, out var translated) && !string.IsNullOrEmpty(translated))
        {
            text = translated;
            return true;
        }

        if (_logger != null && _logger.IsEnabled(LogLevel.Debug) && _loggedMissing.TryAdd((culture, msgid), 0))
        {
            _logger.LogDebug("[Localization] 未找到词条翻译 ({Culture}): {MsgId}", culture, msgid);
        }

        text = msgid;
        return false;
    }

    public MergedCatalog GetCatalog(string culture, string? pluginId = null)
    {
        if (string.IsNullOrWhiteSpace(culture) ||
            string.Equals(culture, UiText.DefaultCulture, StringComparison.OrdinalIgnoreCase))
        {
            return MergedCatalog.Empty;
        }

        var normalizedKey = NormalizePluginKey(pluginId);
        return GetMergedCatalog(culture, normalizedKey);
    }

    private string ResolvePluginKey(Assembly? owner)
    {
        if (owner == null) return string.Empty;
        var asmName = owner.GetName().Name;
        if (string.IsNullOrWhiteSpace(asmName)) return string.Empty;

        lock (_gate)
        {
            return _assemblyToPluginId.TryGetValue(asmName, out var pluginId) ? pluginId : string.Empty;
        }
    }

    private string NormalizePluginKey(string? pluginId)
    {
        if (string.IsNullOrWhiteSpace(pluginId)) return string.Empty;
        lock (_gate)
        {
            if (_assemblyToPluginId.TryGetValue(pluginId, out var mapped))
                return mapped;
            foreach (var p in _plugins)
            {
                if (string.Equals(p.PluginId, pluginId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.AssemblyName, pluginId, StringComparison.OrdinalIgnoreCase))
                {
                    return p.PluginId;
                }
            }
            return string.Empty;
        }
    }

    private MergedCatalog GetMergedCatalog(string culture, string pluginKey)
    {
        return _mergedCache.GetOrAdd((culture, pluginKey), key => BuildMergedCatalog(key.Culture, key.PluginKey));
    }

    private MergedCatalog BuildMergedCatalog(string culture, string pluginKey)
    {
        string? hostDir;
        List<(string PluginId, string AssemblyName, string LocalizationDir)> pluginsSnapshot;
        lock (_gate)
        {
            hostDir = _hostLocalizationDir;
            pluginsSnapshot = new List<(string, string, string)>(_plugins);
        }

        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        var sourceOwner = new Dictionary<string, string>(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(hostDir))
        {
            foreach (var kv in ReadPoEntries(hostDir, culture))
            {
                dict[kv.Key] = kv.Value;
                sourceOwner[kv.Key] = "Host";
            }
        }

        foreach (var plugin in pluginsSnapshot)
        {
            foreach (var kv in ReadPoEntries(plugin.LocalizationDir, culture))
            {
                if (!dict.TryGetValue(kv.Key, out var existing))
                {
                    dict[kv.Key] = kv.Value;
                    sourceOwner[kv.Key] = plugin.PluginId;
                }
                else if (sourceOwner.TryGetValue(kv.Key, out var firstOwner)
                         && !string.Equals(firstOwner, "Host", StringComparison.OrdinalIgnoreCase)
                         && !string.Equals(firstOwner, plugin.PluginId, StringComparison.OrdinalIgnoreCase)
                         && !string.Equals(existing, kv.Value, StringComparison.Ordinal))
                {
                    _logger?.LogWarning(
                        "[Localization] 插件 {PluginB} 与插件 {PluginA} 对词条「{MsgId}」({Culture}) 的翻译冲突（「{ValB}」vs「{ValA}」），全局表保留先加载者 {PluginA}。",
                        plugin.PluginId, firstOwner, kv.Key, culture, kv.Value, existing, firstOwner);
                }
            }
        }

        if (!string.IsNullOrEmpty(pluginKey))
        {
            foreach (var plugin in pluginsSnapshot)
            {
                if (string.Equals(plugin.PluginId, pluginKey, StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var kv in ReadPoEntries(plugin.LocalizationDir, culture))
                    {
                        dict[kv.Key] = kv.Value;
                    }
                    break;
                }
            }
        }

        var frozen = dict.ToFrozenDictionary(StringComparer.Ordinal);
        var etag = ComputeETag(culture, pluginKey, frozen);
        return new MergedCatalog(frozen, etag);
    }

    private IEnumerable<KeyValuePair<string, string>> ReadPoEntries(string dir, string culture)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            yield break;

        var candidates = new List<string>();
        var dash = culture.IndexOf('-');
        if (dash > 0)
        {
            var parent = culture[..dash];
            candidates.Add(Path.Combine(dir, $"{parent}.po"));
        }
        candidates.Add(Path.Combine(dir, $"{culture}.po"));

        foreach (var file in candidates)
        {
            if (!File.Exists(file)) continue;
            POCatalog? catalog = null;
            try
            {
                var parser = new POParser(new POParserSettings
                {
                    ReadHeaderOnly = false,
                    PreserveHeadersOrder = false,
                    SkipInfoHeaders = true
                });
                using var stream = File.OpenRead(file);
                var result = parser.Parse(stream);
                if (result.Success)
                {
                    catalog = result.Catalog;
                }
                else
                {
                    _logger?.LogWarning("[Localization] 解析 PO 文件失败: {File}", file);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "[Localization] 读取 PO 文件异常: {File}", file);
            }

            if (catalog == null) continue;
            foreach (var entry in catalog)
            {
                if (string.IsNullOrEmpty(entry.Key.Id)) continue;
                if (entry.Count > 0 && !string.IsNullOrEmpty(entry[0]))
                {
                    yield return new KeyValuePair<string, string>(entry.Key.Id, entry[0]);
                }
            }
        }
    }

    private static string ComputeETag(string culture, string pluginKey, FrozenDictionary<string, string> entries)
    {
        var sb = new StringBuilder();
        sb.Append(culture).Append('|').Append(pluginKey).Append('|');
        foreach (var kv in entries)
        {
            sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
        }
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return $"\"{Convert.ToHexString(hash, 0, 8).ToLowerInvariant()}\"";
    }
}

public sealed record MergedCatalog(FrozenDictionary<string, string> Entries, string ETag)
{
    public static MergedCatalog Empty { get; } = new(FrozenDictionary<string, string>.Empty, "\"empty\"");
}
