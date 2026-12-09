using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Material.Commands;
using ACLPlugins.Material.Services;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Material.Pages
{
    /// <summary>
    /// 物料审核单据记录页（Tab 页签视图）。
    /// 用户要求：视图仅简单显示物料编码与物料名称。
    /// </summary>
    public class MaterialAuditRecordView : ContentView<MItem>
    {
        protected override void OnGlobal()
        {
            View.ViewCode("MaterialAuditRecord");
            View.DomainName("物料审核单");
            View.ShowAuditProperties();

            View.ConfigureToolbar(t =>
            {
                t.AddCommand<ApproveItemHandler>("审核通过").HasIcon("fluent:checkmark-circle-16-regular");
                t.AddSaveCommand("保存");
            });
        }

        protected override void OnContent()
        {
            // 🌟 按需求：仅简单显示物料编码和物料名称
            View.BindProperty(p => p.Code).Header("物料编码").Readonly();
            View.BindProperty(p => p.Name).Header("物料名称").Readonly();
        }
    }
}
