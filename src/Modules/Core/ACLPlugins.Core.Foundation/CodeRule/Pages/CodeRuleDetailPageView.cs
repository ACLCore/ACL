using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.CodeRule;
using ACLPlugins.Core.Foundation.CodeRule.Services;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.CodeRule.Pages
{
    public class CodeRuleDetailPageView : PageView<CodeRuleDetail>
    {
        protected override void OnGlobal()
        {
            View.DomainName("编码段明细");
            View.AllowRowDrag();
            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddSaveCommand();
                toolbar.AddDeleteCommand();
            });

            View.InsertNewRowAt(NewRowPosition.Last);
        }

        protected override void OnList()
        {
            View.OrderBy(p => p.SortOrder);
            BindSegmentColumns();
        }

        protected override void OnDetails()
        {
            BindSegmentColumns();
        }

        protected override Task OnFetchedAsync(IReadOnlyList<CodeRuleDetail> items, IServiceProvider sp)
        {
            CodeRuleParamBinder.Attach(items, sp);
            return Task.CompletedTask;
        }

        private void BindSegmentColumns()
        {
            View.BindProperty(p => p.AlgorithmClassName).Header("编码段").Required()
                .Width(240)
                .BindDataSource<NumberSegmentDataSource>().AsLookup()
                .DisplayFrom(p => p.AlgorithmName!)
                .Fill<NumberSegmentOption>(fill => fill
                    .Set(p => p.ParamSpecs, r => r.ParamSpecs)
                    .Set(p => p.AlgorithmName, r => r.Name)
                    .Set(p => p.SegmentKind, r => r.SegmentKind)
                    .Set(p => p.AlgorithmRole, r => r.Role)
                    .Set(p => p.AvailableTransforms, r => r.AvailableTransforms));
            View.BindProperty(p => p.ParamValue).Header("参数")
                .UseCell("/_content/ACLPlugins.Core.Foundation/cells/CodeRuleParamCell.vue")
                .Width(280);
        }
    }
}
