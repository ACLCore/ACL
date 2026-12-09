namespace ACLPlugins.Abstractions.Security
{
    /// <summary>
    /// 前端 LocalStorage、Cookie 与客户端会话统一键名定义（避免客户端魔法字符串）
    /// </summary>
    public static class KnownStorageKeys
    {
        /// <summary>访问令牌 (JWT Access Token)，同时用于 LocalStorage 与 HttpOnly Cookie</summary>
        public const string AccessToken = "acl_access_token";

        /// <summary>当前登录用户名</summary>
        public const string UserName = "acl_user_name";

        /// <summary>当前选中的组织上下文编码</summary>
        public const string CurrentOrgId = "acl_current_org_id";

        /// <summary>当前会话企业编码</summary>
        public const string CurrentEnterpriseId = "acl_current_enterprise_id";

        /// <summary>用户拥有的全部组织编码列表 (JSON 字符串)</summary>
        public const string OrgIds = "acl_org_ids";

        /// <summary>当前选中的组织上下文名称</summary>
        public const string CurrentOrgName = "acl_current_org_name";

        /// <summary>当前选中的数据范围节点编码（如车间编码/村居编码）</summary>
        public const string CurrentScopeNode = "acl_current_scope_node";

        /// <summary>当前选中的数据范围节点名称（如车间名称/村居名称）</summary>
        public const string CurrentScopeNodeName = "acl_current_scope_node_name";

        /// <summary>当前选中的数据范围节点类型（如 WORKSHOP / VILLAGE）</summary>
        public const string CurrentScopeNodeType = "acl_current_scope_node_type";

        /// <summary>顶部多标签页打开历史记录 (TagsView)</summary>
        public const string OpenTabs = "acl_open_tabs";
    }
}
