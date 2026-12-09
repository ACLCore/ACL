using ACLPlugins.Shared.Contracts;
using ACL.SharedEntities;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.ClientMetaModel.Extensions;
using ACLPlugins.Core.Framework;

namespace ACLPlugins.SupplierManager
{
    /// <summary>
    /// 供应商物料资质子实体页面视图配置
    /// </summary>
    public class SupplierMaterialPageView : PageViewConfig<SupplierMaterial>
    {
        protected override void OnGlobal()
        {
            View.DomainName("供应商物料资质");
            View.ConfigureToolbar(toolbar =>
            {
                var create = toolbar.AddCreateCommand("新增物料");
                var save = toolbar.AddSaveCommand("保存");
                toolbar.ForCommands(create, save);
                toolbar.AddDeleteCommand("删除");
            });
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.Code).Header("物料编码")
                .BindDataSource("MItem.ByCode").AsLookup()
                .Fill<MItemOption>(fill=>fill
                    .Set(p=>p.MItemId,row=>row.Id)
                    .Set(p=>p.Name,row=>row.Name)
                    .Set(p=>p.Unit,row=>row.UnitCode));

            // 动态条件控制：仅在实体为新建状态 (PersistenceStatus.New) 时允许编辑
            View.BindProperty(p => p.Name).Header("物料名称").Readonly(p => p.PersistenceStatus != PersistenceStatus.New);
            View.BindProperty(p => p.Description).Header("描述");
            View.BindProperty(p => p.Unit).Header("单位");
            View.BindProperty(p => p.Type).Header("类型");
            View.BindProperty(p => p.CreatedBy).Header("创建人").Readonly();
            View.BindProperty(p => p.CreatedAt).Header("创建时间").Readonly();
            View.BindProperty(p => p.UpdatedBy).Header("修改人").Readonly();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.Code).Header("物料编码").Required();
            View.BindProperty(p => p.Name).Header("物料名称").Required();
            View.BindProperty(p => p.Description).Header("描述");
            View.BindProperty(p => p.Unit).Header("单位");
            View.BindProperty(p => p.Type).Header("类型");
        }

        /// <summary>产品等外部 Lookup 弹窗列。</summary>


    }
}
