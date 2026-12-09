using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using ACLPlugins.Core;
using ACLPlugins.Runtime.Services;

namespace ACLPlugins.Host.Services;

public class TagItem
{
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public bool Closable { get; set; } = true;
    public bool IsPinned { get; set; } = false;
}

public class TagsViewService
{
    private readonly PluginManager? _pluginManager;
    private readonly ICustomMenuCatalogStore? _menuCatalog;
    private readonly List<TagItem> _tags = new();
    public IReadOnlyList<TagItem> Tags => _tags.AsReadOnly();
    
    public string ActiveUrl { get; private set; } = "/";
    
    public event Action? OnChange;

    public TagsViewService(PluginManager? pluginManager = null, ICustomMenuCatalogStore? menuCatalog = null)
    {
        _pluginManager = pluginManager;
        _menuCatalog = menuCatalog;

        // Default Dashboard tab (Pinned by default)
        _tags.Add(new TagItem
        {
            Title = "Dashboard",
            Url = "/",
            Closable = false,
            IsPinned = true
        });
    }

    public async Task AddOrSelectTagAsync(string url, string? customTitle = null)
    {
        var normalizedUrl = NormalizeUrl(url);
        ActiveUrl = normalizedUrl;

        var hasExplicitTitle = !string.IsNullOrWhiteSpace(customTitle) ||
            TryGetQueryValue(url, "title", out _);

        var title = !string.IsNullOrWhiteSpace(customTitle) 
            ? customTitle 
            : await ResolveTitleAsync(url);

        var existing = _tags.FirstOrDefault(t => NormalizeUrl(t.Url) == normalizedUrl);
        if (existing == null)
        {
            var newTag = new TagItem
            {
                Title = title,
                Url = normalizedUrl,
                Closable = normalizedUrl != "/",
                IsPinned = normalizedUrl == "/"
            };
            _tags.Add(newTag);
        }
        else
        {
            if (hasExplicitTitle && existing.Title != title)
            {
                existing.Title = title;
            }
        }

        NotifyStateChanged();
    }

    public void TogglePin(string url)
    {
        var normalizedUrl = NormalizeUrl(url);
        var target = _tags.FirstOrDefault(t => NormalizeUrl(t.Url) == normalizedUrl);
        if (target != null && target.Url != "/")
        {
            SetPinned(target.Url, !target.IsPinned);
        }
    }

    public void SetPinned(string url, bool isPinned)
    {
        var normalizedUrl = NormalizeUrl(url);
        var target = _tags.FirstOrDefault(t => NormalizeUrl(t.Url) == normalizedUrl);
        if (target != null && target.Url != "/")
        {
            target.IsPinned = isPinned;
            _tags.Remove(target);

            if (isPinned)
            {
                // Insert after the last pinned item
                int lastPinnedIndex = _tags.FindLastIndex(t => t.IsPinned);
                if (lastPinnedIndex >= 0)
                {
                    _tags.Insert(lastPinnedIndex + 1, target);
                }
                else
                {
                    _tags.Insert(0, target);
                }
            }
            else
            {
                // Insert at the beginning of unpinned items
                int firstUnpinnedIndex = _tags.FindIndex(t => !t.IsPinned);
                if (firstUnpinnedIndex >= 0)
                {
                    _tags.Insert(firstUnpinnedIndex, target);
                }
                else
                {
                    _tags.Add(target);
                }
            }

            NotifyStateChanged();
        }
    }

    public void MoveTag(string sourceUrl, string targetUrl)
    {
        var normSource = NormalizeUrl(sourceUrl);
        var normTarget = NormalizeUrl(targetUrl);
        if (normSource == normTarget || normSource == "/") return; // Dashboard is anchored

        var source = _tags.FirstOrDefault(t => NormalizeUrl(t.Url) == normSource);
        var target = _tags.FirstOrDefault(t => NormalizeUrl(t.Url) == normTarget);
        if (source == null || target == null) return;

        int targetIndex = _tags.IndexOf(target);
        if (target.Url == "/")
        {
            // Insert right after Dashboard
            targetIndex = 1;
        }

        _tags.Remove(source);
        // Match target pinned state if dragged across pinned/unpinned boundaries
        source.IsPinned = target.IsPinned;

        if (targetIndex >= _tags.Count)
        {
            _tags.Add(source);
        }
        else
        {
            _tags.Insert(targetIndex, source);
        }

        NotifyStateChanged();
    }

    public void CloseTag(string url, NavigationManager nav)
    {
        var normalizedUrl = NormalizeUrl(url);
        var target = _tags.FirstOrDefault(t => NormalizeUrl(t.Url) == normalizedUrl);
        if (target != null && target.Closable)
        {
            int index = _tags.IndexOf(target);
            _tags.Remove(target);

            if (ActiveUrl == normalizedUrl && _tags.Any())
            {
                var nextTag = _tags[Math.Min(index, _tags.Count - 1)];
                ActiveUrl = nextTag.Url;
                nav.NavigateTo(nextTag.Url);
            }
            else
            {
                NotifyStateChanged();
            }
        }
    }

    public void CloseTabsToTheRight(string url, NavigationManager nav)
    {
        var normalizedUrl = NormalizeUrl(url);
        var target = _tags.FirstOrDefault(t => NormalizeUrl(t.Url) == normalizedUrl);
        if (target != null)
        {
            int targetIndex = _tags.IndexOf(target);
            var toRemove = _tags.Skip(targetIndex + 1).Where(t => t.Closable && !t.IsPinned).ToList();
            foreach (var t in toRemove)
            {
                _tags.Remove(t);
            }

            if (!_tags.Any(t => NormalizeUrl(t.Url) == NormalizeUrl(ActiveUrl)))
            {
                ActiveUrl = target.Url;
                nav.NavigateTo(target.Url);
            }
            NotifyStateChanged();
        }
    }

    public void CloseOtherTags(string keepUrl, NavigationManager nav)
    {
        var normalizedKeep = NormalizeUrl(keepUrl);
        _tags.RemoveAll(t => t.Closable && !t.IsPinned && NormalizeUrl(t.Url) != normalizedKeep);

        if (NormalizeUrl(ActiveUrl) != normalizedKeep && !_tags.Any(t => NormalizeUrl(t.Url) == NormalizeUrl(ActiveUrl)))
        {
            ActiveUrl = normalizedKeep;
            nav.NavigateTo(normalizedKeep);
        }
        NotifyStateChanged();
    }

    public void CloseAllTags(NavigationManager nav)
    {
        _tags.RemoveAll(t => t.Closable && !t.IsPinned);
        if (!_tags.Any(t => NormalizeUrl(t.Url) == NormalizeUrl(ActiveUrl)))
        {
            var fallback = _tags.FirstOrDefault()?.Url ?? "/";
            ActiveUrl = fallback;
            nav.NavigateTo(fallback);
        }
        NotifyStateChanged();
    }

    public async Task<string> ResolveTitleAsync(string url)
    {
        var trimmed = url.TrimStart('/');
        if (string.IsNullOrEmpty(trimmed)) return "Dashboard";

        // -1. Explicit title from query parameter (e.g. from CommandResult extras: new { title })
        if (TryGetQueryValue(url, "title", out var explicitTitle) && !string.IsNullOrWhiteSpace(explicitTitle))
            return explicitTitle;

        // 0. User-customized menu title from menu catalog
        if (_menuCatalog != null)
        {
            try
            {
                var customMenu = await _menuCatalog.LoadAsync();
                if (customMenu != null)
                {
                    var matchTitle = FindTitleInMenuTree(customMenu, trimmed);
                    if (!string.IsNullOrWhiteSpace(matchTitle))
                    {
                        return matchTitle;
                    }
                }
            }
            catch
            {
                // Fallback on exception
            }
        }

        // 1. Dynamic metadata lookup from PluginManager & IAppResourceProvider
        if (_pluginManager != null)
        {
            try
            {
                foreach (var plugin in _pluginManager.GetActivePlugins())
                {
                    if (plugin.ServiceProvider == null) continue;
                    var providers = plugin.ServiceProvider.GetServices<ACLPlugins.Core.IAppResourceProvider>();
                    foreach (var provider in providers)
                    {
                        foreach (var resource in provider.GetResources())
                        {
                            if (string.IsNullOrEmpty(resource.Path)) continue;

                            var resourcePath = resource.Path.TrimStart('/');
                            var fullExtPath = $"ext/{plugin.Manifest.Name}/{resourcePath}";
                            if (string.Equals(trimmed, resourcePath, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(trimmed, fullExtPath, StringComparison.OrdinalIgnoreCase))
                            {
                                if (!string.IsNullOrWhiteSpace(resource.Name))
                                {
                                    return resource.Name;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Fallback on exception
            }
        }

        // 2. Generic Dynamic Route Parsing (NO hardcoded route strings!)
        var rawSegment = trimmed.Split('/')[^1].Split('?')[0];
        if (string.IsNullOrEmpty(rawSegment)) return "Page";

        var formatted = System.Text.RegularExpressions.Regex.Replace(rawSegment, "([a-z])([A-Z])", "$1 $2");
        return char.ToUpper(formatted[0]) + formatted.Substring(1);
    }

    public string ExportToJson()
    {
        try
        {
            var data = new
            {
                active = ActiveUrl,
                tags = _tags.Select(t => new { title = t.Title, url = t.Url, closable = t.Closable, isPinned = t.IsPinned })
            };
            return System.Text.Json.JsonSerializer.Serialize(data);
        }
        catch
        {
            return string.Empty;
        }
    }

    public async Task ImportFromJsonAsync(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("tags", out var tagsElem) && tagsElem.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var item in tagsElem.EnumerateArray())
                {
                    var title = item.TryGetProperty("title", out var tElem) ? tElem.GetString() : null;
                    var url = item.TryGetProperty("url", out var uElem) ? uElem.GetString() : null;
                    var closable = item.TryGetProperty("closable", out var cElem) ? cElem.GetBoolean() : true;
                    var isPinned = item.TryGetProperty("isPinned", out var pElem) ? pElem.GetBoolean() : (url == "/");

                    if (!string.IsNullOrEmpty(url))
                    {
                        var norm = NormalizeUrl(url);
                        var resolvedTitle = !string.IsNullOrWhiteSpace(title) ? title : await ResolveTitleAsync(url);
                        var existing = _tags.FirstOrDefault(t => NormalizeUrl(t.Url) == norm);
                        if (existing == null)
                        {
                            _tags.Add(new TagItem
                            {
                                Title = resolvedTitle,
                                Url = norm,
                                Closable = norm == "/" ? false : closable,
                                IsPinned = norm == "/" ? true : isPinned
                            });
                        }
                        else
                        {
                            existing.Title = resolvedTitle;
                            existing.IsPinned = norm == "/" ? true : isPinned;
                        }
                    }
                }
            }

            if (root.TryGetProperty("active", out var activeElem))
            {
                var active = activeElem.GetString();
                if (!string.IsNullOrEmpty(active))
                {
                    ActiveUrl = NormalizeUrl(active);
                }
            }

            NotifyStateChanged();
        }
        catch
        {
            // Ignore parse errors
        }
    }

    private static bool TryGetQueryValue(string url, string key, out string? value)
    {
        value = null;
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(key)) return false;

        var qIdx = url.IndexOf('?');
        if (qIdx < 0 || qIdx >= url.Length - 1) return false;

        try
        {
            var queryParams = QueryHelpers.ParseQuery(url.Substring(qIdx));
            if (queryParams.TryGetValue(key, out var raw) && !string.IsNullOrWhiteSpace(raw))
            {
                value = raw.ToString();
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private string NormalizeUrl(string url)
    {
        if (string.IsNullOrEmpty(url)) return "/";
        var trimmed = url.TrimStart('/');
        if (string.IsNullOrEmpty(trimmed)) return "/";

        string result;
        var qIdx = trimmed.IndexOf('?');
        if (qIdx >= 0)
        {
            var path = trimmed.Substring(0, qIdx);
            try
            {
                var queryParams = QueryHelpers.ParseQuery(trimmed.Substring(qIdx));
                var remaining = queryParams
                    .Where(kv => !string.Equals(kv.Key, "title", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(kv => kv.Value.Select(v => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(v ?? "")}"))
                    .ToList();

                result = remaining.Count > 0 ? $"/{path}?{string.Join("&", remaining)}" : $"/{path}";
            }
            catch
            {
                result = "/" + trimmed;
            }
        }
        else
        {
            result = "/" + trimmed;
        }

        return RemapLegacyPath(result);
    }

    /// <summary>
    /// 菜单从旧 Blazor 地址迁到实体 PageView 后，已打开的 tab / 书签仍可能是死链。
    /// </summary>
    private static string RemapLegacyPath(string url)
    {
        var qIdx = url.IndexOf('?');
        var path = qIdx >= 0 ? url[..qIdx] : url;
        var query = qIdx >= 0 ? url[qIdx..] : string.Empty;
        if (string.Equals(path, "/code-rules", StringComparison.OrdinalIgnoreCase))
            return "/view/CodeRule" + query;
        return url;
    }

    private static string? FindTitleInMenuTree(List<ACLPlugins.Core.MenuNode> nodes, string path)
    {
        foreach (var node in nodes)
        {
            if (!string.IsNullOrEmpty(node.Path))
            {
                var nodePath = node.Path.TrimStart('/');
                if (string.Equals(nodePath, path, StringComparison.OrdinalIgnoreCase))
                {
                    return node.ResolvedTitle;
                }
            }
            if (node.Children != null && node.Children.Count > 0)
            {
                var childMatch = FindTitleInMenuTree(node.Children, path);
                if (!string.IsNullOrWhiteSpace(childMatch))
                {
                    return childMatch;
                }
            }
        }
        return null;
    }

    private void NotifyStateChanged() => OnChange?.Invoke();
}
