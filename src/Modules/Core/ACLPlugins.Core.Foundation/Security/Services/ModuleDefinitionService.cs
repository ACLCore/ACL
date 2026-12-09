using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.Security.Services
{
    public class ModuleSyncResult
    {
        public int ModulesAdded { get; set; }
        public int ModulesUpdated { get; set; }
        public int ViewsAdded { get; set; }
        public int ViewsUpdated { get; set; }
        public int ViewsDeleted { get; set; }
        public int ButtonsAdded { get; set; }
        public int ButtonsUpdated { get; set; }
        public int ButtonsDeleted { get; set; }
        public int ApisAdded { get; set; }
        public int ApisUpdated { get; set; }
        public int ApisDeleted { get; set; }
        public int AiToolsAdded { get; set; }
        public int AiToolsUpdated { get; set; }
        public int AiToolsDeleted { get; set; }

        public void Merge(ModuleSyncResult other)
        {
            ApisAdded += other.ApisAdded;
            ApisUpdated += other.ApisUpdated;
            ApisDeleted += other.ApisDeleted;
            AiToolsAdded += other.AiToolsAdded;
            AiToolsUpdated += other.AiToolsUpdated;
            AiToolsDeleted += other.AiToolsDeleted;
            ModulesAdded += other.ModulesAdded;
            ModulesUpdated += other.ModulesUpdated;
            ViewsAdded += other.ViewsAdded;
            ViewsUpdated += other.ViewsUpdated;
            ViewsDeleted += other.ViewsDeleted;
            ButtonsAdded += other.ButtonsAdded;
            ButtonsUpdated += other.ButtonsUpdated;
            ButtonsDeleted += other.ButtonsDeleted;
        }
    }

    /// <summary>
    /// 核心模块定义管理服务。
    /// 提供模块、视图、按钮、API 端点、AI 工具的目录持久化与增量同步。
    /// 目录表只由扫描写入：扫描不到的行直接删除（授权记录只按权限码字符串关联，不引用这些行的 Id）。
    /// </summary>
    public class ModuleDefinitionService
    {
        private readonly ISqlSugarClient _db;
        private readonly IRepository<SysModule> _modules;
        private readonly IRepository<SysPageView> _pageViews;
        private readonly IRepository<SysViewCommand> _commands;
        private readonly IRepository<SysPermGrant> _grants;
        private readonly IRepository<SysModuleApi> _apis;
        private readonly IRepository<SysModuleAiTool> _aiTools;
        private readonly IUnitOfWorkManager _uow;
        private readonly ACLPlugins.Security.ICurrentUserService? _currentUser;

        public static readonly Type[] CatalogTables =
        {
            typeof(SysModule), typeof(SysPageView), typeof(SysViewCommand),
            typeof(SysModuleApi), typeof(SysModuleAiTool)
        };

        private static readonly Type[] TransactionTables = CatalogTables.Append(typeof(SysPermGrant)).ToArray();

        public ModuleDefinitionService(
            ISqlSugarClient db,
            IRepository<SysModule> modules,
            IRepository<SysPageView> pageViews,
            IRepository<SysViewCommand> commands,
            IRepository<SysModuleApi> apis,
            IRepository<SysModuleAiTool> aiTools,
            IUnitOfWorkManager uow,
            IRepository<SysPermGrant> grants,
            ACLPlugins.Security.ICurrentUserService? currentUser = null)
        {
            _db = db;
            _modules = modules;
            _pageViews = pageViews;
            _commands = commands;
            _apis = apis;
            _aiTools = aiTools;
            _uow = uow;
            _grants = grants;
            _currentUser = currentUser;
        }

        /// <summary>没有的目录表建出来；已经有的表按设计决定 0004 补缺列。</summary>
        public static void EnsureCatalogSchema(ISqlSugarClient db)
        {
            new SqlSugarDbContext(db).InitTables(CatalogTables);
        }

        public async Task<List<SysModule>> GetAllModulesAsync()
        {
            return (await _modules.GetListAsync())
                .OrderBy(m => m.SortOrder)
                .ThenBy(m => m.ModuleCode, StringComparer.Ordinal)
                .ToList();
        }

        public Task<SysModule?> GetModuleByIdAsync(long moduleId)
        {
            return _modules.FindAsync(moduleId);
        }

        public async Task<List<SysModule>> GetModuleTreeAsync()
        {
            var modules = await GetAllModulesAsync();
            foreach (var module in modules)
            {
                var pageViews = module.PageViews;
                foreach (var view in pageViews)
                {
                    _ = view.Buttons;
                }
                _ = module.Apis;
                _ = module.AiTools;
            }
            return modules;
        }

        public async Task<ModuleSyncResult> SyncAllModulesAsync(List<ScannedModuleDto> scannedModules)
        {
            ModuleSyncResult result = null!;
            await _uow.ExecuteTransactionAsync(async () =>
            {
                result = new ModuleSyncResult();
                foreach (var scanned in scannedModules)
                    result.Merge(await SyncScannedModuleCoreAsync(scanned));
            }, TransactionTables);
            _currentUser?.InvalidatePermissions();
            return result;
        }

        /// <summary>
        /// 按扫描结果同步单个插件（ModuleCode = 程序集名）。
        /// 插件加载时调用；假定权限表已由 Foundation 建好。
        /// </summary>
        public async Task<ModuleSyncResult> SyncScannedModuleAsync(ScannedModuleDto scanned)
        {
            if (scanned == null) throw new ArgumentNullException(nameof(scanned));

            ModuleSyncResult result = null!;
            await _uow.ExecuteTransactionAsync(async () =>
            {
                result = await SyncScannedModuleCoreAsync(scanned);
            }, TransactionTables);
            _currentUser?.InvalidatePermissions();
            return result;
        }

        private async Task<ModuleSyncResult> SyncScannedModuleCoreAsync(ScannedModuleDto scanned)
        {
            var result = new ModuleSyncResult();
            // 模块编码也有唯一索引：插件还在就恢复被软删的模块，而不是插入重复键。
            var module = (await _db.Queryable<SysModule>().ClearFilter<ISoftDelete>()
                .Where(m => m.ModuleCode == scanned.ModuleCode)
                .Take(1)
                .ToListAsync()).FirstOrDefault();

            if (module == null)
            {
                module = new SysModule
                {
                    ModuleCode = scanned.ModuleCode,
                    DisplayName = scanned.DisplayName,
                    Tags = scanned.Tags,
                    Description = scanned.Description,
                    SortOrder = scanned.SortOrder,
                    IsBuiltIn = false,
                    IsEnabled = true
                };
                await _modules.InsertAsync(module);
                result.ModulesAdded++;
            }
            else
            {
                module.DisplayName = scanned.DisplayName;
                module.Tags = scanned.Tags;
                module.Description = scanned.Description;
                module.SortOrder = scanned.SortOrder;
                module.IsDeleted = false;
                await _modules.UpdateAsync(module);
                result.ModulesUpdated++;
            }

            result.Merge(await SyncSingleModuleCoreAsync(module.Id, scanned.PageViews));
            if (scanned.Routes != null)
            {
                result.Merge(await SyncApisForModuleAsync(module.Id, scanned.Routes));
                result.Merge(await SyncAiToolsForModuleAsync(module.Id, scanned.Routes));
            }
            return result;
        }

        /// <summary>
        /// 只同步视图/按钮（不含 API/AI）。整模块重扫请用 <see cref="SyncScannedModuleAsync"/>。
        /// </summary>
        public async Task<ModuleSyncResult> SyncSingleModuleAsync(long moduleId, List<ScannedPageViewDto> pageViews)
        {
            ModuleSyncResult result = null!;
            await _uow.ExecuteTransactionAsync(async () =>
            {
                result = await SyncSingleModuleCoreAsync(moduleId, pageViews);
            }, TransactionTables);
            _currentUser?.InvalidatePermissions();
            return result;
        }

        private async Task<ModuleSyncResult> SyncSingleModuleCoreAsync(long moduleId, List<ScannedPageViewDto> pageViews)
        {
            var result = new ModuleSyncResult();

            var existingViews = await _db.Queryable<SysPageView>().Where(v => v.ModuleId == moduleId).ToListAsync();

            foreach (var existingView in existingViews.Where(v => !pageViews.Any(s => SameResource(s, v))).ToList())
            {
                var buttonCount = await _db.Queryable<SysViewCommand>().Where(b => b.PageViewId == existingView.Id).CountAsync();
                if (existingView.ResourceKind == "Lookup")
                {
                    var codes = await _db.Queryable<SysViewCommand>().Where(b => b.PageViewId == existingView.Id)
                        .Select(b => b.ButtonCode).ToListAsync();
                    if (codes.Count > 0) await _grants.HardDeleteAsync(grant => codes.Contains(grant.PermissionCode));
                }
                if (buttonCount > 0)
                {
                    await _commands.HardDeleteAsync(b => b.PageViewId == existingView.Id);
                    result.ButtonsDeleted += buttonCount;
                }
                await _pageViews.HardDeleteAsync(existingView);
                existingViews.Remove(existingView);
                result.ViewsDeleted++;
            }

            foreach (var newView in pageViews)
            {
                var existingView = existingViews.FirstOrDefault(v => SameResource(newView, v));

                if (existingView == null)
                {
                    var entity = new SysPageView
                    {
                        ModuleId = moduleId,
                        ViewCode = newView.ViewCode,
                        DisplayName = newView.DisplayName,
                        SortOrder = newView.SortOrder,
                        Description = newView.Description,
                        ResourceKind = string.IsNullOrWhiteSpace(newView.ResourceKind) ? "Page" : newView.ResourceKind
                    };
                    await _pageViews.InsertAsync(entity);
                    result.ViewsAdded++;

                    foreach (var btn in newView.Buttons)
                    {
                        await _commands.InsertAsync(new SysViewCommand
                        {
                            PageViewId = entity.Id,
                            ButtonCode = btn.ButtonCode,
                            DisplayName = btn.DisplayName,
                            Icon = btn.Icon,
                            IsEnabled = true,
                            SortOrder = btn.SortOrder,
                            Description = btn.Description
                        });
                        result.ButtonsAdded++;
                    }
                }
                else
                {
                    existingView.DisplayName = newView.DisplayName;
                    existingView.SortOrder = newView.SortOrder;
                    existingView.Description = newView.Description;
                    existingView.ResourceKind = string.IsNullOrWhiteSpace(newView.ResourceKind) ? "Page" : newView.ResourceKind;
                    await _pageViews.UpdateAsync(existingView);
                    result.ViewsUpdated++;

                    result.Merge(await SyncButtonsForViewAsync(existingView.Id, newView.Buttons));
                }
            }

            return result;
        }

        private static bool SameResource(ScannedPageViewDto scanned, SysPageView stored)
        {
            if (!string.Equals(scanned.ViewCode, stored.ViewCode, StringComparison.Ordinal)) return false;
            var scannedKind = string.IsNullOrWhiteSpace(scanned.ResourceKind) ? "Page" : scanned.ResourceKind;
            var storedKind = string.IsNullOrWhiteSpace(stored.ResourceKind) ? "Page" : stored.ResourceKind;
            return string.Equals(scannedKind, storedKind, StringComparison.Ordinal);
        }

        private async Task<ModuleSyncResult> SyncButtonsForViewAsync(long pageViewId, List<ScannedButtonDto> newButtons)
        {
            var result = new ModuleSyncResult();
            var existingButtons = await _db.Queryable<SysViewCommand>().Where(b => b.PageViewId == pageViewId).ToListAsync();

            var removedIds = existingButtons.Where(eb => !newButtons.Any(b => b.ButtonCode == eb.ButtonCode)).Select(eb => eb.Id).ToList();
            if (removedIds.Count > 0)
            {
                await _commands.HardDeleteAsync(b => removedIds.Contains(b.Id));
                existingButtons.RemoveAll(b => removedIds.Contains(b.Id));
                result.ButtonsDeleted += removedIds.Count;
            }

            foreach (var newBtn in newButtons)
            {
                var existingBtn = existingButtons.FirstOrDefault(b => b.ButtonCode == newBtn.ButtonCode);
                if (existingBtn == null)
                {
                    await _commands.InsertAsync(new SysViewCommand
                    {
                        PageViewId = pageViewId,
                        ButtonCode = newBtn.ButtonCode,
                        DisplayName = newBtn.DisplayName,
                        Icon = newBtn.Icon,
                        IsEnabled = true,
                        SortOrder = newBtn.SortOrder,
                        Description = newBtn.Description
                    });
                    result.ButtonsAdded++;
                }
                else
                {
                    existingBtn.DisplayName = newBtn.DisplayName;
                    existingBtn.Icon = newBtn.Icon;
                    existingBtn.SortOrder = newBtn.SortOrder;
                    existingBtn.Description = newBtn.Description;
                    await _commands.UpdateAsync(existingBtn);
                    result.ButtonsUpdated++;
                }
            }

            return result;
        }

        /// <summary>鉴权方式：Anonymous（匿名）、LoginOnly（只要登录）、Permission（需权限码）。</summary>
        public static string AuthModeOf(ApiFunctionInfo route)
        {
            if (route.AllowAnonymous) return "Anonymous";
            return string.IsNullOrWhiteSpace(route.Permission) ? "LoginOnly" : "Permission";
        }

        private static string VerbOf(ApiFunctionInfo route)
            => string.IsNullOrWhiteSpace(route.HttpMethod) ? "*" : route.HttpMethod.ToUpperInvariant();

        /// <summary>
        /// 同步模块的 API 端点。键为 (FullPath, HttpMethod)，与路由器的键一致，Ordinal；
        /// PermissionCode 原样复制路由的 Permission。扫描不到的行直接删除。
        /// 标了 AI 工具的路由只进 AI 工具表，不在接口页签再出现一次。
        /// </summary>
        private async Task<ModuleSyncResult> SyncApisForModuleAsync(long moduleId, IReadOnlyList<ApiFunctionInfo> routes)
        {
            var result = new ModuleSyncResult();
            var existing = await _db.Queryable<SysModuleApi>().Where(a => a.ModuleId == moduleId).ToListAsync();
            var hit = new HashSet<long>();
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            var sort = 0;

            foreach (var route in routes.Where(r => !r.IsAiTool))
            {
                var verb = VerbOf(route);
                if (!seenKeys.Add($"{route.FullPath}\n{verb}")) continue;

                var row = existing.FirstOrDefault(a =>
                    string.Equals(a.FullPath, route.FullPath, StringComparison.Ordinal)
                    && string.Equals(a.HttpMethod, verb, StringComparison.Ordinal));
                var isNew = row == null;
                row ??= new SysModuleApi
                {
                    ModuleId = moduleId,
                    FullPath = route.FullPath,
                    HttpMethod = verb
                };
                row.ServiceName = route.ServiceName;
                row.MethodName = route.MethodName;
                row.Description = string.IsNullOrWhiteSpace(route.Description) ? null : route.Description;
                row.AuthMode = AuthModeOf(route);
                row.PermissionCode = string.IsNullOrWhiteSpace(route.Permission) ? null : route.Permission;
                row.SortOrder = sort++;

                if (isNew)
                {
                    await _apis.InsertAsync(row);
                    result.ApisAdded++;
                }
                else
                {
                    await _apis.UpdateAsync(row);
                    result.ApisUpdated++;
                }
                hit.Add(row.Id);
            }

            foreach (var stale in existing.Where(a => !hit.Contains(a.Id)))
            {
                await _apis.HardDeleteAsync(stale);
                result.ApisDeleted++;
            }

            return result;
        }

        /// <summary>
        /// 同步模块的 AI 工具：取 IsAiTool 且有工具名的路由（与 AiToolCatalog 同一判定）。
        /// 工具名全局唯一、不区分大小写；工具换了模块就改 ModuleId。
        /// </summary>
        private async Task<ModuleSyncResult> SyncAiToolsForModuleAsync(long moduleId, IReadOnlyList<ApiFunctionInfo> routes)
        {
            var result = new ModuleSyncResult();
            var tools = routes
                .Where(r => r.IsAiTool && !string.IsNullOrWhiteSpace(r.AiToolName) && !string.IsNullOrWhiteSpace(r.Permission))
                .GroupBy(r => r.AiToolName!, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
            var names = tools.Select(t => t.AiToolName!).ToList();

            var own = await _db.Queryable<SysModuleAiTool>().Where(t => t.ModuleId == moduleId).ToListAsync();
            var others = names.Count == 0
                ? new List<SysModuleAiTool>()
                : await _db.Queryable<SysModuleAiTool>().Where(t => t.ModuleId != moduleId).ToListAsync();
            var hit = new HashSet<long>();
            var sort = 0;

            foreach (var route in tools)
            {
                var row = own.FirstOrDefault(t => string.Equals(t.ToolName, route.AiToolName, StringComparison.OrdinalIgnoreCase))
                          ?? others.FirstOrDefault(t => string.Equals(t.ToolName, route.AiToolName, StringComparison.OrdinalIgnoreCase));
                var isNew = row == null;
                row ??= new SysModuleAiTool();
                row.ModuleId = moduleId;
                row.ToolName = route.AiToolName!;
                row.ToolDescription = string.IsNullOrWhiteSpace(route.AiToolDescription) ? null : route.AiToolDescription;
                row.PromptTitle = string.IsNullOrWhiteSpace(route.AiToolPromptTitle) ? null : route.AiToolPromptTitle;
                row.ConfirmBeforeExecute = route.AiToolConfirmBeforeExecute;
                row.ServiceName = route.ServiceName;
                row.MethodName = route.MethodName;
                row.HttpMethod = VerbOf(route);
                row.FullPath = route.FullPath;
                row.PermissionCode = route.Permission!;
                row.SortOrder = sort++;

                if (isNew)
                {
                    await _aiTools.InsertAsync(row);
                    result.AiToolsAdded++;
                }
                else
                {
                    await _aiTools.UpdateAsync(row);
                    result.AiToolsUpdated++;
                }
                hit.Add(row.Id);
            }

            foreach (var stale in own.Where(t => !hit.Contains(t.Id)))
            {
                await _aiTools.HardDeleteAsync(stale);
                result.AiToolsDeleted++;
            }

            return result;
        }
    }
}
