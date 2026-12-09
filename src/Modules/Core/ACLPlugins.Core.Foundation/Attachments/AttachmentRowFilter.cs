using System;
using System.Linq.Expressions;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Data.Security;

namespace ACLPlugins.Core.Foundation.Attachments
{
    /// <summary>
    /// 附件能不能看、能不能删由宿主单据决定（<see cref="AttachmentAccess"/>：宿主权限 + 宿主行在不在范围内）。
    /// 有意如此：列表这里不加行过滤，有 SysAttachment.View 权限的人能看全表（与 AttachmentAccess 的现有规则一致）；
    /// 单个附件的下载、删除仍由 AttachmentAccess 按宿主单据检查。
    /// 登记本身让仓储在没有登录用户时拒绝读写附件表，系统代码须显式 LoadAll。
    /// </summary>
    public sealed class AttachmentRowFilter : IEntityRowFilter<SysAttachment>
    {
        public bool CheckNewValues => false;
        public Task<Expression<Func<SysAttachment, bool>>?> GetAsync(IServiceProvider sp)
            => Task.FromResult<Expression<Func<SysAttachment, bool>>?>(null);
    }
}
