using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Foundation.CodeRule.Services;
using ACLPlugins.Core.Foundation.Seeding;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.CodeRule.Pages
{
    public class CodeRulePageView : PageView<ACL.SharedEntities.CodeRule>
    {
        private const string TypeMaintainHint = "规则类别在「数据模型 → 模型定义 → 编码规则类别 → 模型数据」中维护";

        protected override void OnGlobal()
        {
            View.DomainName("编码规则");
            View.EagerLoad(p => p.Details);
            View.BindChildProperty(p => p.Details).Header("编码段");

            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddEditCommand();
                toolbar.AddSaveCommand();
                toolbar.AddDeleteCommand();
                toolbar.AddCommand("PreviewCode", "预览编码")
                    .HasIcon("fluent:eye-16-regular")
                    .WithCommandJs("/_content/ACLPlugins.Core.Foundation/commands/PreviewCodeCommand.js");
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.Code).Header("规则编号").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Name).Header("规则名称").SearchLike().EnableSearchOnEnter();
            BindTypeLookup(View.BindProperty(p => p.Type).Header("规则类别"));
        }

        protected override void OnList()
        {
            View.OrderBy(p => p.Code);
            View.BindProperty(p => p.Code).Header("规则编号").Width(160).Info("业务对象生成规则唯一标识");
            View.BindProperty(p => p.Name).Header("规则名称").Width(200);
            BindTypeLookup(View.BindProperty(p => p.Type).Header("规则类别").Width(140));
            View.BindProperty(p => p.Description).Header("描述");
        }

        protected override void OnDetails()
        {
            View.ColumnDefinitions("1fr", "1fr");
            View.BindProperty(p => p.Code).Header("规则编号").Required()
                .GridRow(1).GridColumn(1).Info("业务对象生成规则唯一标识");
            View.BindProperty(p => p.Name).Header("规则名称").Required()
                .GridRow(1).GridColumn(2);
            BindTypeLookup(View.BindProperty(p => p.Type).Header("规则类别").Required()
                .GridRow(2).GridColumn(1));
            View.BindProperty(p => p.Description).Header("描述")
                .GridRow(2).GridColumn(2);
        }

        private static void BindTypeLookup(PropertyBuilder<ACL.SharedEntities.CodeRule, string> bind) =>
            bind.Info(TypeMaintainHint)
                .BindDataSource("ContentItem").AsLookup()
                .Parameter("types", CodeRuleCategorySeeder.ContentType)
                .DisplayFrom(p => p.TypeName!);

        protected override async Task OnFetchedAsync(IReadOnlyList<ACL.SharedEntities.CodeRule> items, IServiceProvider sp)
        {
            foreach (var rule in items)
                CodeRuleParamBinder.Attach(rule.Details, sp);

            if (items.Count == 0) return;
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var rows = await db.Queryable<ContentItemRecord>()
                .Where(r => r.ContentType == CodeRuleCategorySeeder.ContentType)
                .ToListAsync();
            var byCode = rows
                .Where(r => !string.IsNullOrWhiteSpace(r.Code))
                .GroupBy(r => r.Code!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? g.Key,
                    StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
                item.LoadTypeName(byCode.GetValueOrDefault(item.Type));
        }
    }
}
