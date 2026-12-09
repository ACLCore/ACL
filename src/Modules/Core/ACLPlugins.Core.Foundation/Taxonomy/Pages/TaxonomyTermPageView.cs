using System;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Foundation.Taxonomy.Services;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.Taxonomy.Pages
{
    /// <summary>
    /// 层级分类节点树：TreeGrid 行内编辑 + 行拖拽改 ParentId / SortOrder。
    /// </summary>
    public class TaxonomyTermPageView : PageView<TaxonomyTerm>
    {
        protected override void OnGlobal()
        {
            View.DomainName("层级明细");
            // 默认 Inline：在树上直接改编码/名称，拖拽改父级；弹窗易漏 TaxonomyId 且 Cascader 难标红
            View.ShowAuditProperties();
            View.AllowRowDrag();
            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCreateCommand();
                toolbar.AddSaveCommand();
                toolbar.AddDeleteCommand();
            });
        }

        protected override void OnQuery()
        {
            View.ColumnDefinitions("260px", "260px", "260px");
            View.BindProperty(p => p.Code).Header("层级代码").GridRow(1).GridColumn(1).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.Name).Header("层级名称").GridRow(1).GridColumn(2).SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").GridRow(1).GridColumn(3).AsCheckbox();
        }

        protected override void OnList()
        {
            View.UseTreeGrid(x => x.ParentId, cfg =>
            {
                cfg.Line = true;
                cfg.ExpandAll = true;
                cfg.RootParentValue = "0";
                cfg.Indent = 16;
            });
            View.OrderBy(p => p.SortOrder).OrderBy(p => p.Code);
            View.BindProperty(p => p.Name).Header("层级名称").Required().AsTreeNode();
            View.BindProperty(p => p.Code).Header("层级代码").Required();
            View.BindProperty(p => p.Level).Header("层级序列").Readonly();
            View.BindProperty(p => p.SortOrder).Header("排序号").AsNumber();
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox();
        }

        protected override void OnDetails()
        {
            View.ColumnDefinitions("1fr", "1fr");
            View.BindProperty(p => p.Code).Header("层级代码").Required()
                .GridRow(1).GridColumn(1);
            View.BindProperty(p => p.Name).Header("层级名称").Required()
                .GridRow(1).GridColumn(2);
            View.BindProperty(p => p.ParentId).Header("上级层级")
                .GridRow(2).GridColumn(1)
                .BindDataSource<TaxonomyParentDataSource>().AsLookup()
                .Parameter("taxonomyId",row=>row.TaxonomyId)
                .Parameter("currentId",row=>row.Id,required:false);
            View.BindProperty(p => p.SortOrder).Header("排序号").AsNumber().DefaultValue(0)
                .GridRow(2).GridColumn(2);
            View.BindProperty(p => p.IsEnabled).Header("是否启用").AsCheckbox().DefaultValue(true)
                .GridRow(3).GridColumn(1);
            View.BindProperty(p => p.Description).Header("说明").AsMemo()
                .GridRow(4).GridColumn(1).GridColSpan(2);
        }



    }
}
