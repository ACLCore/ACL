namespace ACLPlugins.Abstractions.Routing
{
    /// <summary>
    /// ACL 框架标准 HTTP 请求与响应头常量定义（杜绝魔法字符串）
    /// </summary>
    public static class AclHttpHeaders
    {
        /// <summary>
        /// 当前登录用户名 (如 "admin")
        /// </summary>
        public const string UserName = "X-User-Name";

        /// <summary>
        /// 当前登录用户唯一 ID
        /// </summary>
        public const string UserId = "X-User-Id";

        /// <summary>
        /// 当前组织 / 工厂编码 (如 "1001")
        /// </summary>
        public const string OrgId = "X-Org-Id";

        /// <summary>
        /// 当前会话企业编码。与 JWT 声明 <c>EnterpriseId</c> 同名，登录、刷新、切组织时写回。
        /// </summary>
        public const string EnterpriseId = "X-EnterpriseId";

        /// <summary>
        /// 当前多租户 ID
        /// </summary>
        public const string TenantId = "X-Tenant-Id";

        /// <summary>
        /// 客户端真实 IP 地址
        /// </summary>
        public const string ClientIp = "X-Client-IP";

        /// <summary>
        /// 接口执行耗时响应头（毫秒）
        /// </summary>
        public const string ResponseTimeMs = "X-Response-Time-Ms";

        /// <summary>
        /// W3C 标准 Server-Timing 响应头
        /// </summary>
        public const string ServerTiming = "Server-Timing";
    }
}
