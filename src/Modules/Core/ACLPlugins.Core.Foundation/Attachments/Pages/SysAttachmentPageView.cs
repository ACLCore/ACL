using ACL.SharedEntities;
using ACLPlugins.Core.Foundation.FileStorage;
using ACLPlugins.Core.PageConfig;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.Attachments.Pages
{
    public class SysAttachmentPageView : PageView<SysAttachment>
    {
        protected override void OnGlobal()
        {
            View.DomainName("全部附件");
            View.SetEditMode(EditMode.Dialog);
            View.SetDialogWidth("640px");
            View.UsePageConfig(SysAttachmentPageCodes.PageCode, cfg =>
            {
                cfg.RegisterCustomConfig(
                    SysAttachmentPageCodes.StorageKey,
                    "存储提供者",
                    new FileStorageOptions(),
                    description: "全站附件落盘位置：本地、MinIO、FTP、Amazon S3 或 Azure（已安装对应存储插件时自动显示）。");
                FileStorageFieldSpecs.Decorate(cfg.Definitions);
            });
            View.ConfigureToolbar(toolbar =>
            {
                toolbar.AddCommand("UploadAttachment", "上传")
                    .HasIcon("fluent:arrow-upload-24-regular")
                    .WithCommandJs("/_content/ACLPlugins.Core.Foundation/commands/UploadAttachmentCommand.js");
                toolbar.AddCommand("DownloadAttachment", "下载")
                    .HasIcon("fluent:arrow-download-24-regular")
                    .WithAppearance("stealth")
                    .WithCommandJs("/_content/ACLPlugins.Core.Foundation/commands/DownloadAttachmentCommand.js");
                toolbar.AddDeleteCommand();
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.OwnerType).Header("宿主实体").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.FileName).Header("文件名").SearchLike().EnableSearchOnEnter();
            View.BindProperty(p => p.CreatedAt).Header("上传时间").AsDateRange();
        }

        protected override void OnList()
        {
            View.OrderByDescending(p => p.CreatedAt);
            View.BindProperty(p => p.OwnerType).Header("宿主实体");
            View.BindProperty(p => p.OwnerId).Header("宿主Id");
            View.BindProperty(p => p.FileName).Header("文件名")
                .UseCell("/_content/ACLPlugins.Core/vue-components/views/components/AttachmentFileNameCell.vue");
            View.BindProperty(p => p.SizeBytes).Header("大小");
            View.BindProperty(p => p.CreatedAt).Header("上传时间");
        }

        protected override void OnDetails()
        {
            View.ColumnDefinitions("1fr", "1fr");
            View.BindProperty(p => p.OwnerType).Header("宿主实体").Readonly();
            View.BindProperty(p => p.OwnerId).Header("宿主Id").Readonly();
            View.BindProperty(p => p.Slot).Header("附件槽位").Readonly();
            View.BindProperty(p => p.StorageProfile).Header("存储档案").Readonly();
            View.BindProperty(p => p.FileName).Header("文件名").Readonly();
            View.BindProperty(p => p.Extension).Header("扩展名").Readonly();
            View.BindProperty(p => p.ContentType).Header("类型").Readonly();
            View.BindProperty(p => p.SizeBytes).Header("大小").Readonly();
            View.BindProperty(p => p.StorageKey).Header("存储键").Readonly().ColSpan(2);
        }
    }
}
