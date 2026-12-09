using Microsoft.Extensions.Logging;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Attachments;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.Attachments
{
    public enum AttachmentAction
    {
        /// <summary>列出、下载、预览。</summary>
        View,
        /// <summary>上传。</summary>
        Upload,
        /// <summary>删除。</summary>
        Delete
    }

    /// <summary>
    /// 附件权限跟着宿主单据走：看附件要能看宿主，传或删附件要能改宿主，宿主行还必须在当前用户的数据范围内。
    /// 管理员不受限；“全部附件”页的查看、删除权限可以看、删任意附件（这些行本来就在该页列表里）。
    /// 宿主实体没有页面或未注册的附件，只有上述两类人能碰。
    /// 删除另有一层：匹配宿主的 <see cref="IAttachmentDeleteGuard"/> 在管理员和目录删除权限放行之前执行。
    /// </summary>
    public static class AttachmentAccess
    {
        /// <summary>
        /// 把客户端传来的宿主实体名补成 "模块:实体"。不同模块可能有同名实体，
        /// 附件必须记住属于哪个模块，鉴权时才不会借用另一个模块同名实体的权限。
        /// 已带模块前缀时校验它与当前解析结果一致。
        /// </summary>
        public static bool TryQualifyOwner(string ownerType, out string qualified, out string error)
        {
            var entity = AttachmentOwner.EntityOf(ownerType);
            var given = AttachmentOwner.ModuleOf(ownerType);
            var module = EntityPermission.ResolveModule(entity);
            error = string.Empty;
            qualified = $"{module}:{entity}";
            if (given != null && !string.Equals(given, module, StringComparison.OrdinalIgnoreCase))
            {
                error = $"宿主模块不匹配：[{ownerType}] 当前属于模块 {module}。";
                return false;
            }
            return true;
        }

        /// <summary>允许时返回 null，否则返回拒绝原因。ownerType 为 "模块:实体"。</summary>
        /// <summary>宿主模块/页面无法确认时：只给管理员，不回显宿主类型名。</summary>
        public const string AdminOnlyMessage = "仅管理员可访问此附件。";

        public static async Task<string?> CheckAsync(
            IServiceProvider sp,
            string qualifiedOwnerType,
            long ownerId,
            AttachmentAction action,
            string? attachmentOrgId = null)
        {
            var user = sp.GetService<ICurrentUserService>();
            if (user == null || string.IsNullOrEmpty(user.UserId))
                return "未登录。";

            // 单据状态禁删先于管理员和“全部附件”删除权限，否则已完成单据的附件会被这两类放行删掉。
            if (action == AttachmentAction.Delete)
            {
                foreach (var guard in sp.GetServices<IAttachmentDeleteGuard>())
                {
                    if (!string.Equals(guard.OwnerType, qualifiedOwnerType, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var denied = await guard.CheckDeleteAsync(ownerId, CancellationToken.None);
                    if (denied != null)
                        return denied;
                }
            }

            if (await user.IsUnrestrictedAsync())
                return null;

            var catalogAction = action switch
            {
                AttachmentAction.View => "View",
                AttachmentAction.Delete => "Delete",
                _ => null
            };
            var orgMatches = string.IsNullOrWhiteSpace(attachmentOrgId)
                || string.Equals(attachmentOrgId, IHasOrg.Global, StringComparison.OrdinalIgnoreCase)
                || string.Equals(attachmentOrgId, user.OrgId, StringComparison.OrdinalIgnoreCase);
            if (catalogAction != null
                && orgMatches
                && await user.HasPermissionAsync(EntityPermission.For(nameof(SysAttachment), catalogAction)))
                return null;

            var ownerType = AttachmentOwner.EntityOf(qualifiedOwnerType);
            var ownerModule = AttachmentOwner.ModuleOf(qualifiedOwnerType);
            if (ownerModule == null || !string.Equals(ownerModule, EntityPermission.ResolveModule(ownerType), StringComparison.OrdinalIgnoreCase))
                return AdminOnlyMessage;

            if (EntityRegistry.GetEntityType(ownerType) == null || PageViewLocator.FindConfigType(ownerType) == null)
                return AdminOnlyMessage;

            var hostAction = action == AttachmentAction.View ? "View" : "Save";
            var code = EntityPermission.For(ownerType, hostAction);
            if (!await user.HasPermissionAsync(code))
                {
                // 权限码与宿主实体只进服务端日志，客户端只见「无权限」
                Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<Microsoft.Extensions.Logging.ILoggerFactory>(sp)
                    ?.CreateLogger("AttachmentAccess")
                    .LogWarning("附件{Action}无权限：缺少 {Permission}（宿主 {OwnerType}）", action, code, ownerType);
                return ACLPlugins.Abstractions.Routing.ForbiddenException.NoPermissionMessage;
            }

            // 数据操作按实体登记的行范围过滤，查不到就是不在范围内
            var page = await new DataOperations(sp).GetAllPagedAsync(ownerType, $"Id eq {ownerId}", pageSize: 1);
            if (page.Items.Count == 0)
                return "宿主单据不存在，或不在你的数据范围内。";

            return null;
        }
    }
}
