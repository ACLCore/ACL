using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Attachments;
using ACLPlugins.Abstractions.FileStorage;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 通用附件。任意实体用 OwnerType + OwnerId 挂接，不进宿主表。
    /// </summary>
    [Table("SYS_ATTACHMENT")]
    [HardDelete]
    [BusinessRules(typeof(SysAttachmentRules))]
    public partial class SysAttachment : OrgEntity
    {
        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(128)]
        [Display(Name = "宿主实体")]
        public partial string OwnerType { get; set; }

        [Required]
        [Display(Name = "宿主Id")]
        public partial long OwnerId { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(64)]
        [Display(Name = "附件槽位")]
        public partial string? Slot { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(260)]
        [Display(Name = "文件名")]
        public partial string FileName { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(16)]
        [Display(Name = "扩展名")]
        public partial string Extension { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(120)]
        [Display(Name = "类型")]
        public partial string ContentType { get; set; }

        [Display(Name = "大小")]
        public partial long SizeBytes { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(400)]
        [Display(Name = "存储键")]
        public partial string StorageKey { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(64)]
        [Display(Name = "存储档案")]
        public partial string? StorageProfile { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [MaxLength(64)]
        [Display(Name = "文件摘要")]
        public partial string? Sha256 { get; set; }
    }

    public static class SysAttachmentRules
    {
        public static async Task OnSavingAsync(SysAttachment entity, DataAction action, IServiceProvider sp)
        {
            ReadOnlyTable.DenyCreateUpdate(action, "请在具体业务单据的附件页签上传文件。");

            if (action != DataAction.Delete)
                return;

            var target = entity;
            if (entity.Id != 0)
            {
                var repo = sp.GetService<IRepository<SysAttachment>>();
                if (repo != null)
                    target = await repo.FindAsync(entity.Id) ?? entity;
            }

            if (!string.IsNullOrWhiteSpace(target.OwnerType))
            {
                foreach (var guard in sp.GetServices<IAttachmentDeleteGuard>())
                {
                    if (!string.Equals(guard.OwnerType, target.OwnerType, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var denied = await guard.CheckDeleteAsync(target.OwnerId, CancellationToken.None);
                    if (denied != null)
                        throw new ForbiddenException(denied);
                }
            }

            var storageKey = target.StorageKey;
            if (string.IsNullOrWhiteSpace(storageKey))
                return;

            var registry = sp.GetService<IFileStoreRegistry>();
            var fallbackStore = registry == null ? sp.GetService<IFileStore>() : null;
            if (registry == null && fallbackStore == null)
                return;

            var storageProfile = target.StorageProfile;
            var logger = sp.GetService<ILoggerFactory>()?.CreateLogger(nameof(SysAttachmentRules));
            async Task DeletePhysicalAsync()
            {
                try
                {
                    if (registry != null)
                    {
                        using var lease = await registry.AcquireAsync(storageProfile);
                        await lease.Store.DeleteAsync(storageKey);
                    }
                    else
                    {
                        await fallbackStore!.DeleteAsync(storageKey);
                    }
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "附件数据库记录已删除，但物理文件清理失败：{StorageKey}", storageKey);
                }
            }

            if (SaveBatch.Current != null)
                SaveBatch.Current.OnCommitted(DeletePhysicalAsync);
            else
                await DeletePhysicalAsync();
        }
    }
}
