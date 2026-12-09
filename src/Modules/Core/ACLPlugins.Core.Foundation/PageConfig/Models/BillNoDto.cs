namespace ACLPlugins.Core.Foundation.PageConfig.Models
{
    /// <summary>
    /// 页面编码规则发号结果。新增时写入实体单号字段。
    /// </summary>
    public sealed class BillNoDto
    {
        public string PropertyName { get; set; } = "no";
        public string Value { get; set; } = string.Empty;
    }
}
