using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 内容定义的并发行。模型、字段、组件分行存放，这一行的 ETag 表示整份快照有没有被别人保存过。
    /// </summary>
    [Table("SYS_CONTENT_CATALOG")]
    [HardDelete]
    public class ContentCatalogRecord : BaseEntity
    {
    }
}
