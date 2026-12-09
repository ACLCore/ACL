namespace ACLPlugins.Data
{
    /// <summary>
    /// 软删除。查询过滤器默认排除 <see cref="IsDeleted"/> 为 true 的行。
    /// 谁删、何时删复用实体上的 <c>UpdatedBy</c> / <c>UpdatedAt</c>，不再单开删除审计列。
    /// 标了 <c>[HardDelete]</c> 时 DeleteAsync 物理删行；不写则软删。
    /// </summary>
    public interface ISoftDelete
    {
        bool IsDeleted { get; set; }
    }
}
