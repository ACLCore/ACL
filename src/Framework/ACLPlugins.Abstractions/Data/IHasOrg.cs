namespace ACLPlugins.Data
{
    /// <summary>
    /// 行属于一个组织、一个企业。查询按当前会话过滤；没有声明该接口的表不带这两列。
    /// 需要全局行（所有组织共用）的表实现 <see cref="IHasSharedOrg"/>。
    /// </summary>
    public interface IHasOrg
    {
        /// <summary>组织与企业标识的最大长度。</summary>
        public const int MaxLength = 32;

        /// <summary>
        /// 全局行的组织/企业标记。两列都 NOT NULL，不再用空串表示全局（Oracle 会把空串存成 NULL）。
        /// 只有系统会话（DataAuthContext.LoadAll）能写；真实组织编码不能是它。
        /// </summary>
        public const string Global = "*";

        /// <summary>是不是全局标记。</summary>
        public static bool IsGlobal(string? value) => value?.Trim() == Global;

        /// <summary>会话组织。插入后不再修改。</summary>
        string OrgId { get; set; }

        /// <summary>会话企业。插入后不再修改。会话没有企业时查询不加此条件。</summary>
        string EnterpriseId { get; set; }
    }
}
