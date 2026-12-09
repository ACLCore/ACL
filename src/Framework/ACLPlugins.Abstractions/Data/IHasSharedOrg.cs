namespace ACLPlugins.Data
{
    /// <summary>
    /// 行可以是全局的，也可以属于一个组织、一个企业：空字符串表示所有组织（企业）共用。
    /// 查询按当前会话过滤，全局行与本组织行可见；按主键改删、新增都不能越出这两种范围。
    /// 与 <see cref="IHasOrg"/> 不同，新增时不按会话盖章，组织由调用方决定（留空即全局）。
    /// </summary>
    public interface IHasSharedOrg
    {
        /// <summary>组织；<c>*</c> 为全局。插入后不再修改。</summary>
        string OrgId { get; set; }

        /// <summary>企业；<c>*</c> 为全局。插入后不再修改。</summary>
        string EnterpriseId { get; set; }
    }
}
