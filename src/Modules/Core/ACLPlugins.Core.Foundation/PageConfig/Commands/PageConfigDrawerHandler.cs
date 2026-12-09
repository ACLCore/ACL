using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.FileStorage;
using ACLPlugins.Abstractions.PageConfig;
using ACLPlugins.Abstractions.Print;
using ACLPlugins.Commands;
using ACLPlugins.Core.Foundation.Attachments;
using ACLPlugins.Core.Foundation.FileStorage;
using ACLPlugins.Core.Foundation.PageConfig.Models;
using ACLPlugins.Core.Foundation.PageConfig.Services;
using ACLPlugins.Core.PageConfig;
using ACLPlugins.Data;
using ACLPlugins.Security;
using PageConfigEntity = ACL.SharedEntities.PageConfig.PageConfig;

namespace ACLPlugins.Core.Foundation.PageConfig.Commands
{
    /// <summary>
    /// 页面配置命令：HTTP 加载/保存，弹窗由 Vue <c>AclDialog</c> 统一挂载。
    /// </summary>
    [Command(
        Name = "PageConfigDrawer",
        Label = "页面配置",
        Icon = "fluent:settings-24-regular",
        RequiresBlazorCircuit = false,
        AllowAnonymous = false
    )]
    public class PageConfigDrawerHandler : ICommandHandler, ICommandPermissionSource
    {
        private readonly IRepository<PageConfigEntity> _pageConfigRepo;
        private readonly IRepository<ACL.SharedEntities.CodeRule> _codeRuleRepo;
        private readonly IPageConfigService _pageConfigService;
        private readonly ICurrentUserService? _currentUser;
        private readonly IReadOnlyList<IFileStorageProvider> _storageProviders;
        private readonly FileStorageSecretProtector _secretProtector;
        private readonly IPrintTemplateCatalog? _printTemplateCatalog;

        public PageConfigDrawerHandler(
            IRepository<PageConfigEntity> pageConfigRepo,
            IRepository<ACL.SharedEntities.CodeRule> codeRuleRepo,
            IPageConfigService pageConfigService,
            ICurrentUserService? currentUser = null,
            IEnumerable<IFileStorageProvider>? storageProviders = null,
            FileStorageSecretProtector? secretProtector = null,
            IPrintTemplateCatalog? printTemplateCatalog = null)
        {
            _pageConfigRepo = pageConfigRepo ?? throw new ArgumentNullException(nameof(pageConfigRepo));
            _codeRuleRepo = codeRuleRepo ?? throw new ArgumentNullException(nameof(codeRuleRepo));
            _pageConfigService = pageConfigService ?? throw new ArgumentNullException(nameof(pageConfigService));
            _currentUser = currentUser;
            _storageProviders = storageProviders?.ToList() ?? [];
            _secretProtector = secretProtector ?? new FileStorageSecretProtector();
            _printTemplateCatalog = printTemplateCatalog;
        }

        public IReadOnlyList<string> GetRequiredPermissions(string payloadJson)
        {
            var payload = ParsePayload(payloadJson);
            var pageCode = PageConfigPageCodeResolver.Resolve(payload.PageCode, payload.EntityName);
            var code = PageConfigRegistry.ResolvePermission(pageCode, payload.ViewCode);
            return string.IsNullOrWhiteSpace(code) ? Array.Empty<string>() : new[] { code };
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var payload = ParsePayload(payloadJson);
            var pageCode = PageConfigPageCodeResolver.Resolve(payload.PageCode, payload.EntityName);
            if (string.IsNullOrWhiteSpace(pageCode))
            {
                return CommandResult.Fail("未能识别当前页面标识 (PageCode)");
            }

            if (string.Equals(payload.Action, "save", StringComparison.OrdinalIgnoreCase))
            {
                if (payload.Items == null || payload.Items.Count == 0)
                    return CommandResult.Fail("没有可保存的配置项。");

                foreach (var item in payload.Items)
                {
                    var isAttachmentStorage = _storageProviders.Count > 0
                        && string.Equals(pageCode, SysAttachmentPageCodes.PageCode, StringComparison.OrdinalIgnoreCase)
                        && SysAttachmentPageCodes.IsStorageConfigKey(item.ConfigKey);

                    var valueToSave = item.ConfigValue ?? string.Empty;
                    if (isAttachmentStorage)
                    {
                        using (DataAuthContext.LoadAll("全站文件存储配置统一存取全局作用域"))
                        {
                            var existingRaw = await _pageConfigService.GetValueAsync(pageCode, item.ConfigKey, orgId: OrgScope.Global);
                            valueToSave = _secretProtector.ProtectJson(valueToSave, _storageProviders, existingRaw);
                            await _pageConfigService.SaveConfigAsync(
                                pageCode,
                                item.ConfigKey,
                                valueToSave,
                                operatorUser: _currentUser?.UserName ?? "system",
                                orgId: OrgScope.Global);
                        }
                        continue;
                    }

                    await _pageConfigService.SaveConfigAsync(
                        pageCode,
                        item.ConfigKey,
                        valueToSave,
                        operatorUser: _currentUser?.UserName ?? "system",
                        orgId: payload.OrgId);
                }

                return CommandResult.Success($"页面【{pageCode}】业务配置已保存并即时生效！", refresh: false);
            }

            return CommandResult.Ok(await BuildModelAsync(pageCode, payload));
        }

        private async Task<PageConfigDrawerModel> BuildModelAsync(string pageCode, PageConfigPayload payload)
        {
            var codeRules = await _codeRuleRepo.GetListAsync(r => !r.IsDeleted);
            var ruleOptions = codeRules.Select(r => new CodeRuleOptionDto
            {
                Id = r.Id.ToString(),
                Code = r.Code,
                Name = r.Name
            }).OrderBy(r => r.Code).ToList();

            var isAttachmentPage = string.Equals(pageCode, SysAttachmentPageCodes.PageCode, StringComparison.OrdinalIgnoreCase);
            var orgId = isAttachmentPage ? OrgScope.Global : ResolveDrawerOrg(payload.OrgId);
            IReadOnlyList<PageConfigEntity> saved;
            if (isAttachmentPage)
            {
                using (DataAuthContext.LoadAll("全站文件存储配置统一读取全局作用域"))
                    saved = await _pageConfigRepo.GetListAsync(c => c.PageCode == pageCode);
            }
            else
            {
                saved = await _pageConfigRepo.GetListAsync(c => c.PageCode == pageCode);
            }
            var registryDefs = PageConfigRegistry.GetDefinitions(pageCode);
            var items = new List<PageConfigDrawerItemModel>();

            foreach (var def in registryDefs
                .OrderBy(d => d.ConfigKey, StringComparer.OrdinalIgnoreCase))
            {
                var cfg = PageConfigSummary.Pick(saved, pageCode, def.ConfigKey, orgId);
                var currentValue = PageConfigSummary.CurrentValue(cfg, def);
                if (_storageProviders.Count > 0
                    && string.Equals(pageCode, SysAttachmentPageCodes.PageCode, StringComparison.OrdinalIgnoreCase)
                    && SysAttachmentPageCodes.IsStorageConfigKey(def.ConfigKey))
                {
                    currentValue = _secretProtector.MaskJson(currentValue, _storageProviders);
                }
                items.Add(new PageConfigDrawerItemModel
                {
                    Id = cfg?.Id.ToString() ?? "0",
                    ConfigKey = def.ConfigKey,
                    ConfigName = PageConfigSummary.DisplayName(def),
                    ConfigType = def.ConfigType ?? string.Empty,
                    ConfigValue = currentValue,
                    DefaultValue = def.DefaultValue,
                    Description = def.Description ?? cfg?.Description,
                    IsActive = cfg?.IsActive ?? true,
                    FieldSpecs = ResolveFieldSpecs(pageCode, def.ConfigKey, def.FieldSpecs)
                });
            }

            var printTemplateOptions = new List<PrintTemplateOptionDto>();
            if (_printTemplateCatalog != null)
            {
                var templates = await _printTemplateCatalog.ListActiveAsync();
                printTemplateOptions = templates.Select(t => new PrintTemplateOptionDto
                {
                    Id = t.Id,
                    Code = t.Code,
                    Name = t.Name,
                    Engine = t.Engine
                }).ToList();
            }

            return new PageConfigDrawerModel
            {
                PageCode = pageCode,
                ViewCode = payload.ViewCode,
                PageTitle = payload.DomainName ?? pageCode,
                OrgId = orgId,
                AvailableCodeRules = ruleOptions,
                AvailablePrintTemplates = printTemplateOptions,
                Items = items
            };
        }

        /// <summary>抽屉编辑当前会话组织。请求里带了组织就用那个，否则用登录组织。</summary>
        private string ResolveDrawerOrg(string? requested)
        {
            if (!string.IsNullOrWhiteSpace(requested))
                return OrgScope.OrGlobal(requested);
            return OrgScope.OrGlobal(_currentUser?.OrgId);
        }

        private List<ACLPlugins.Core.CodeRule.CodeRuleParamSpec>? ResolveFieldSpecs(
            string pageCode,
            string configKey,
            List<ACLPlugins.Core.CodeRule.CodeRuleParamSpec>? fallback)
        {
            if (_storageProviders.Count == 0)
                return fallback;
            if (!string.Equals(pageCode, SysAttachmentPageCodes.PageCode, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(configKey, SysAttachmentPageCodes.StorageKey, StringComparison.OrdinalIgnoreCase))
                return fallback;
            return FileStorageFieldCatalog.Build(_storageProviders);
        }

        private static PageConfigPayload ParsePayload(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new PageConfigPayload();
            try
            {
                return JsonSerializer.Deserialize<PageConfigPayload>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                }) ?? new PageConfigPayload();
            }
            catch
            {
                return new PageConfigPayload();
            }
        }
    }
}
