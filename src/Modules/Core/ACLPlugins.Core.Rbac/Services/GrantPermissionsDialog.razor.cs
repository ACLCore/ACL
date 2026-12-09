using ACLPlugins.Core.Rbac.Models;
using ACLPlugins.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.FluentUI.AspNetCore.Components;

namespace ACLPlugins.Core.Rbac.Services;

public partial class GrantPermissionsDialog
{
    private enum CatalogFilter
    {
        All,
        Page,
        Lookup,
        Api,
        Ai,
        Granted
    }

    [Parameter]
    public GrantPermissionsDialogModel Content { get; set; } = default!;

    private readonly HashSet<string> _expandedModules = new(StringComparer.OrdinalIgnoreCase);
    private CatalogFilter _filter = CatalogFilter.All;
    private PermissionCatalogNode? _selectedModule;
    private PermissionCatalogNode? _selectedView;
    private string _searchText = string.Empty;

    private static readonly Dictionary<string, string> CrudLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["View"] = "查看",
        ["Add"] = "新增",
        ["Save"] = "保存",
        ["Delete"] = "删除",
        ["Export"] = "导出"
    };

    private static readonly Dictionary<string, string> CrudDescriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["View"] = "浏览此页面的数据列表与详情",
        ["Add"] = "允许新建单据或添加数据行",
        ["Save"] = "允许修改并保存已有数据记录",
        ["Delete"] = "允许删除单据或移除数据行",
        ["Export"] = "允许导出 Excel 报表与清单"
    };

    private string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value ?? string.Empty;
            ApplySearchExpansion();
            EnsureSelectionVisible();
        }
    }

    private void OnSearchInput(ChangeEventArgs e)
    {
        SearchText = e.Value?.ToString() ?? string.Empty;
    }

    private void ClearSearch()
    {
        SearchText = string.Empty;
    }

    private int SelectedCount => CountSelected(CodesInScope());

    private int TotalCount => CodesInScope().Count();

    protected override void OnInitialized()
    {
        foreach (var mod in Content.Tree)
        {
            if (CountSelected(GetModuleCodes(mod)) > 0)
            {
                _expandedModules.Add(GetNodeKey(mod));
            }
        }

        EnsureSelectionVisible();
    }

    private void SetFilter(CatalogFilter filter)
    {
        _filter = filter;
        EnsureSelectionVisible();
    }

    private static string GetNodeKey(PermissionCatalogNode node)
        => string.IsNullOrWhiteSpace(node.Key) ? node.Code : node.Key;

    private static bool IsApi(PermissionCatalogNode view)
        => string.Equals(view.Type, "Api", StringComparison.OrdinalIgnoreCase);

    private static bool IsAi(PermissionCatalogNode view)
        => string.Equals(view.Type, "Ai", StringComparison.OrdinalIgnoreCase);

    private static string KindLabel(PermissionCatalogNode view)
        => IsLookup(view) ? "选择器" : IsApi(view) ? "API" : IsAi(view) ? "AI" : "菜单";

    private bool IsExpanded(string moduleKey) => _expandedModules.Contains(moduleKey);

    private bool IsModuleOverview(PermissionCatalogNode mod)
        => _selectedView == null
           && _selectedModule != null
           && GetNodeKey(_selectedModule) == GetNodeKey(mod);

    private void SelectModule(PermissionCatalogNode mod)
    {
        var key = GetNodeKey(mod);
        if (IsModuleOverview(mod))
        {
            _expandedModules.Remove(key);
            _selectedModule = null;
            return;
        }

        _selectedModule = mod;
        _selectedView = null;
        _expandedModules.Add(key);
    }

    private void ApplySearchExpansion()
    {
        if (string.IsNullOrWhiteSpace(_searchText)) return;
        foreach (var mod in Content.Tree)
        {
            if (ModuleMatchesSearch(mod, includeChildren: true))
            {
                _expandedModules.Add(GetNodeKey(mod));
            }
        }
    }

    private bool HasSearch => !string.IsNullOrWhiteSpace(_searchText);

    private bool MatchesSearch(string? text)
        => !HasSearch
           || (!string.IsNullOrWhiteSpace(text)
               && text.Contains(_searchText, StringComparison.OrdinalIgnoreCase));

    private bool ModuleMatchesSearch(PermissionCatalogNode mod, bool includeChildren)
    {
        if (!HasSearch) return true;
        if (MatchesSearch(mod.Title) || MatchesSearch(mod.Code)) return true;
        return includeChildren && mod.Children.Any(view => ViewMatchesSearch(mod, view));
    }

    private bool ViewMatchesSearch(PermissionCatalogNode mod, PermissionCatalogNode view)
    {
        if (!HasSearch) return true;
        if (MatchesSearch(view.Title) || MatchesSearch(view.Code)) return true;
        return view.Children.Any(a => MatchesSearch(a.Title) || MatchesSearch(a.Code));
    }

    private IEnumerable<PermissionCatalogNode> GetVisibleModules()
        => Content.Tree.Where(ModuleIsListed);

    private bool ModuleIsListed(PermissionCatalogNode mod)
    {
        if (HasSearch && !ModuleMatchesSearch(mod, includeChildren: true)) return false;
        if (_filter == CatalogFilter.Api)
            return mod.Children.Any(view => IsApi(view) && GetVisibleActions(mod, view).Any());
        if (_filter == CatalogFilter.Ai)
            return mod.Children.Any(view => IsAi(view) && GetVisibleActions(mod, view).Any());
        if (_filter == CatalogFilter.Granted)
            return mod.Children.Any(view => CountSelected(GetViewCodes(view)) > 0);
        if (GetVisibleViews(mod).Any()) return true;
        if (_filter is CatalogFilter.Page or CatalogFilter.Lookup) return false;
        return mod.Children.Any(view => (IsApi(view) || IsAi(view)) && GetVisibleActions(mod, view).Any());
    }

    private IEnumerable<PermissionCatalogNode> GetVisibleViews(PermissionCatalogNode mod)
    {
        if (_filter == CatalogFilter.Api || _filter == CatalogFilter.Ai)
            return Array.Empty<PermissionCatalogNode>();

        IEnumerable<PermissionCatalogNode> views = HasSearch
            && !MatchesSearch(mod.Title) && !MatchesSearch(mod.Code)
            ? mod.Children.Where(view => ViewMatchesSearch(mod, view))
            : mod.Children;

        return views.Where(view =>
        {
            if (IsApi(view) || IsAi(view)) return false;
            if (_filter == CatalogFilter.Lookup && !IsLookup(view)) return false;
            if (_filter == CatalogFilter.Page && !IsMenu(view)) return false;
            if (!GetVisibleActions(mod, view).Any()) return false;
            if (_filter == CatalogFilter.Granted && CountSelected(GetViewCodes(view)) == 0) return false;
            return true;
        });
    }

    private IEnumerable<PermissionCatalogNode> GetVisibleActions(PermissionCatalogNode mod, PermissionCatalogNode view)
    {
        var actions = ActionsOf(view).Where(c => !string.IsNullOrWhiteSpace(c.Code));
        if (!HasSearch) return actions;
        if (MatchesSearch(mod.Title) || MatchesSearch(mod.Code)
            || MatchesSearch(view.Title) || MatchesSearch(view.Code))
        {
            return actions;
        }

        return actions.Where(a => MatchesSearch(a.Title) || MatchesSearch(a.Code));
    }

    private void SelectView(PermissionCatalogNode mod, PermissionCatalogNode view)
    {
        _selectedModule = mod;
        _selectedView = view;
        _expandedModules.Add(GetNodeKey(mod));
    }

    private void SelectCurrentView()
    {
        if (_selectedView != null)
        {
            OnViewToggle(_selectedView, true);
        }
    }

    private void ClearCurrentView()
    {
        if (_selectedView != null)
        {
            OnViewToggle(_selectedView, false);
        }
    }

    private bool IsViewSelected(PermissionCatalogNode mod, PermissionCatalogNode view)
        => _selectedModule != null
           && _selectedView != null
           && GetNodeKey(_selectedModule) == GetNodeKey(mod)
           && GetNodeKey(_selectedView) == GetNodeKey(view);

    private bool ShowApiOnModule => _filter != CatalogFilter.Ai;

    private bool ShowAiOnModule => _filter != CatalogFilter.Api;

    private string ModuleOverviewBadge => _filter switch
    {
        CatalogFilter.Api => "API",
        CatalogFilter.Ai => "AI",
        _ => "API / AI"
    };

    private string ModuleOverviewEmpty => _filter switch
    {
        CatalogFilter.Api => "这个模块没有 API 权限",
        CatalogFilter.Ai => "这个模块没有 AI 权限",
        _ => "这个模块没有 API 或 AI 权限"
    };

    private void EnsureSelectionVisible()
    {
        if (_selectedView != null && _selectedModule != null
            && GetVisibleViews(_selectedModule).Any(v => GetNodeKey(v) == GetNodeKey(_selectedView)))
        {
            return;
        }

        if (_selectedModule != null
            && GetVisibleModules().Any(m => GetNodeKey(m) == GetNodeKey(_selectedModule)))
        {
            var view = GetVisibleViews(_selectedModule).FirstOrDefault();
            if (view != null && _selectedView != null)
            {
                SelectView(_selectedModule, view);
                return;
            }

            _selectedView = null;
            return;
        }

        foreach (var mod in GetVisibleModules())
        {
            var view = GetVisibleViews(mod).FirstOrDefault();
            if (view == null) continue;
            SelectView(mod, view);
            return;
        }

        var firstModule = GetVisibleModules().FirstOrDefault();
        if (firstModule != null)
        {
            _selectedModule = firstModule;
            _selectedView = null;
            return;
        }

        _selectedModule = null;
        _selectedView = null;
    }

    private static IEnumerable<PermissionCatalogNode> GetCrudActions(PermissionCatalogNode view)
    {
        foreach (var verb in PermissionCodes.CrudVerbs)
        {
            var action = view.Children.FirstOrDefault(c =>
                PermissionCodes.TryParse(c.Code, out _, out _, out var parsed)
                && parsed.Equals(verb, StringComparison.Ordinal));
            if (action != null) yield return action;
        }
    }

    private static IEnumerable<PermissionCatalogNode> GetExtraActions(PermissionCatalogNode view)
        => ActionsOf(view).Where(c =>
            !string.IsNullOrWhiteSpace(c.Code)
            && PermissionCodes.TryParse(c.Code, out _, out _, out var action)
            && !PermissionCodes.IsCrudVerb(action));

    private static string? GetActionVerb(string code)
    {
        if (PermissionCodes.TryParse(code, out _, out _, out var verb))
        {
            return verb;
        }
        return null;
    }

    private static Icon ActionIcon(string? verb)
    {
        if (string.Equals(verb, "View", StringComparison.OrdinalIgnoreCase))
            return new Microsoft.FluentUI.AspNetCore.Components.Icons.Regular.Size16.Eye();
        if (string.Equals(verb, "Add", StringComparison.OrdinalIgnoreCase))
            return new Microsoft.FluentUI.AspNetCore.Components.Icons.Regular.Size16.Add();
        if (string.Equals(verb, "Save", StringComparison.OrdinalIgnoreCase))
            return new Microsoft.FluentUI.AspNetCore.Components.Icons.Regular.Size16.Save();
        if (string.Equals(verb, "Delete", StringComparison.OrdinalIgnoreCase))
            return new Microsoft.FluentUI.AspNetCore.Components.Icons.Regular.Size16.Delete();
        if (string.Equals(verb, "Export", StringComparison.OrdinalIgnoreCase))
            return new Microsoft.FluentUI.AspNetCore.Components.Icons.Regular.Size16.ArrowDownload();

        return new Microsoft.FluentUI.AspNetCore.Components.Icons.Regular.Size16.Flash();
    }

    private static string ActionLabel(PermissionCatalogNode action)
    {
        if (!string.IsNullOrWhiteSpace(action.Title)
            && !action.Title.Equals(action.Code, StringComparison.OrdinalIgnoreCase))
        {
            return action.Title;
        }

        if (PermissionCodes.TryParse(action.Code, out _, out _, out var verb)
            && CrudLabels.TryGetValue(verb, out var label))
        {
            return label;
        }

        return action.Title ?? action.Code;
    }

    private string ActionDescription(PermissionCatalogNode action)
    {
        var inclusion = InclusionDescription(action.Code);
        if (!string.IsNullOrEmpty(inclusion)) return inclusion;
        // 1. 优先使用自身配置的描述（EntityCommandMeta.Description 或 [Command(Description="...")]）
        if (!string.IsNullOrWhiteSpace(action.Description))
        {
            return action.Description;
        }

        // 2. 没有自定义描述时，回退到通用内置 CrudDescriptions
        if (PermissionCodes.TryParse(action.Code, out _, out _, out var verb)
            && CrudDescriptions.TryGetValue(verb, out var desc))
        {
            return desc;
        }

        return action.Title ?? action.Code;
    }

    private static string? GetApiMethod(PermissionCatalogNode action)
    {
        var raw = action.Description?.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var space = raw.IndexOf(' ');
        var method = space > 0 ? raw[..space] : raw;
        return string.IsNullOrWhiteSpace(method) ? null : method.ToUpperInvariant();
    }

    private static string? GetApiPath(PermissionCatalogNode action)
    {
        var raw = action.Description?.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var space = raw.IndexOf(' ');
        if (space <= 0 || space >= raw.Length - 1) return null;
        return raw[(space + 1)..].Trim();
    }

    private static string GetApiMethodCss(string? method)
    {
        if (string.IsNullOrWhiteSpace(method)) return string.Empty;
        return method.ToUpperInvariant() switch
        {
            "GET" => "is-get",
            "POST" => "is-post",
            "PUT" => "is-put",
            "PATCH" => "is-patch",
            "DELETE" => "is-delete",
            _ => string.Empty
        };
    }

    private static bool IsMenu(PermissionCatalogNode view) => !IsApi(view) && !IsAi(view) && !IsLookup(view);

    private IEnumerable<string> CodesInScope()
        => Content.Tree.SelectMany(ModuleCodesInScope);

    private IEnumerable<string> ModuleCodesInScope(PermissionCatalogNode mod)
    {
        if (_filter == CatalogFilter.Api) return CodesOf(mod, IsApi);
        if (_filter == CatalogFilter.Ai) return CodesOf(mod, IsAi);
        if (_filter == CatalogFilter.Lookup) return CodesOf(mod, IsLookup);
        if (_filter == CatalogFilter.Page) return CodesOf(mod, IsMenu);
        return GetModuleCodes(mod);
    }

    private IEnumerable<(string Label, int Selected, int Total)> ModuleCountParts(PermissionCatalogNode mod)
    {
        if (_filter == CatalogFilter.Api) return new[] { CountPart(mod, "API", IsApi) };
        if (_filter == CatalogFilter.Ai) return new[] { CountPart(mod, "AI", IsAi) };
        if (_filter == CatalogFilter.Lookup) return new[] { CountPart(mod, "选择器", IsLookup) };
        if (_filter == CatalogFilter.Page) return new[] { CountPart(mod, "菜单", IsMenu) };

        var codes = GetModuleCodes(mod).ToList();
        return new[] { ("", CountSelected(codes), codes.Count) };
    }

    private (string Label, int Selected, int Total) CountPart(
        PermissionCatalogNode mod, string label, Func<PermissionCatalogNode, bool> match)
    {
        var codes = CodesOf(mod, match).ToList();
        return (label, CountSelected(codes), codes.Count);
    }

    private static IEnumerable<string> CodesOf(PermissionCatalogNode mod, Func<PermissionCatalogNode, bool> match)
        => mod.Children.Where(match).SelectMany(GetViewCodes);

    private int CountSelected(IEnumerable<string> codes)
        => codes.Count(IsSelected);

    private bool? GetCheckState(IEnumerable<string> codes)
    {
        var list = codes.ToList();
        if (list.Count == 0) return false;
        var selected = CountSelected(list);
        if (selected == 0) return false;
        if (selected == list.Count) return true;
        return null;
    }

    private static IEnumerable<string> GetModuleCodes(PermissionCatalogNode mod)
        => mod.Children.SelectMany(GetViewCodes);

    private static IEnumerable<string> GetViewCodes(PermissionCatalogNode view)
        => ActionsOf(view).Where(c => !string.IsNullOrWhiteSpace(c.Code)).Select(c => c.Code);

    private static IEnumerable<PermissionCatalogNode> ActionsOf(PermissionCatalogNode view)
        => IsLookup(view) ? new[] { view } : view.Children;

    private static bool IsLookup(PermissionCatalogNode view) => view.Type == "Lookup";
    private bool IsSelected(string code) => Content.EffectivePermissions.EffectiveCodes.Contains(code);
    private bool IsDirect(string code) => Content.SelectedCodes.Contains(code);
    private string GrantStatus(string code) => IsDirect(code) ? "单独授予" : IsSelected(code) ? "自动包含" : "未授予";

    private string PermissionTitle(string code)
    {
        foreach (var module in Content.Tree)
        foreach (var view in module.Children)
        foreach (var action in ActionsOf(view))
            if (action.Code == code) return IsLookup(view) ? action.Title : $"{view.Title} · {action.Title}";
        return code;
    }

    private string InclusionDescription(string code)
    {
        if (Content.EffectivePermissions.Sources.TryGetValue(code, out var roots))
        {
            var sources = roots.Where(x => x != code).Select(PermissionTitle).ToList();
            if (sources.Count > 0) return "自动包含于：" + string.Join("、", sources);
        }
        var included = Content.Implications.Expand(new[] { code }).EffectiveCodes
            .Where(x => x != code && x.StartsWith("LOOKUP.", StringComparison.Ordinal)).Select(PermissionTitle).ToList();
        return included.Count > 0 ? "包含：" + string.Join("、", included) : "";
    }

    private void OnToggle(string code, bool isChecked)
        => PermissionCodes.Toggle(Content.SelectedCodes, code, isChecked);

    private void OnModuleToggle(PermissionCatalogNode mod, bool isChecked)
    {
        foreach (var code in ModuleCodesInScope(mod).ToList())
        {
            ApplyBulk(code, isChecked);
        }
    }

    private void OnViewToggle(PermissionCatalogNode view, bool isChecked)
    {
        foreach (var code in GetViewCodes(view).ToList())
        {
            ApplyBulk(code, isChecked);
        }
    }

    private void ApplyBulk(string code, bool isChecked)
    {
        if (isChecked)
        {
            if (!IsDirect(code)) OnToggle(code, true);
        }
        else if (IsDirect(code))
        {
            OnToggle(code, false);
        }
    }

    private void ApplyViewReadOnly()
    {
        if (_selectedView == null) return;
        OnViewToggle(_selectedView, false);
        foreach (var action in GetCrudActions(_selectedView))
        {
            if (PermissionCodes.TryParse(action.Code, out _, out _, out var verb)
                && string.Equals(verb, "View", StringComparison.Ordinal))
            {
                OnToggle(action.Code, true);
            }
        }
    }

    private void SelectAll()
    {
        foreach (var code in CodesInScope())
        {
            Content.SelectedCodes.Add(code);
        }
    }

    private void ClearAll()
    {
        foreach (var code in CodesInScope().ToList())
        {
            Content.SelectedCodes.Remove(code);
        }
    }
}
