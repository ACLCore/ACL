using System;
using System.Linq.Expressions;
using ACLPlugins.Data;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 组织/企业隔离的唯一规则源（查询过滤、仓储保存与内容管理均以此为准）；全局行标记为 <c>*</c>（两列 NOT NULL）。
    /// 系统会话不受限；用户会话须有组织，读本组织及 <c>*</c>，写/改/删仅限本组织（无企业时仅限企业 <c>*</c>）。
    /// </summary>
    public sealed class OrgScope
    {
        public const string Global = IHasOrg.Global;

        private OrgScope(bool system, string org, string? enterprise)
        {
            IsSystem = system;
            Org = org;
            Enterprise = enterprise;
        }

        /// <summary>系统会话：不过滤，可写全局行。</summary>
        public static OrgScope System { get; } = new(true, Global, null);

        public bool IsSystem { get; }

        /// <summary>用户会话的组织（系统会话为 *）。</summary>
        public string Org { get; }

        /// <summary>用户会话的企业；null 表示会话没有企业（此时按 * 处理，见 <see cref="OwnEnterprise"/>）。</summary>
        public string? Enterprise { get; }

        /// <summary>按当前用户求范围。用户会话缺组织直接拒绝。</summary>
        public static OrgScope For(ICurrentUserService? user)
        {
            // 只有显式开的系统会话（DataAuthContext.LoadAll）不受限；没有登录用户不再当作系统
            if (DataAuthContext.IsLoadAll)
                return System;
            if (user == null || string.IsNullOrWhiteSpace(user.UserId))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("没有登录会话，不能读写组织数据；系统代码请显式开系统会话（DataAuthContext.LoadAll）。");
            return ForSession(user.OrgId, user.EnterpriseId);
        }

        /// <summary>按会话里的组织/企业求范围（令牌声明、显式指定）。</summary>
        public static OrgScope ForSession(string? orgId, string? enterpriseId)
        {
            var org = Normalize(orgId)
                ?? throw new ACLPlugins.Abstractions.Routing.ForbiddenException("当前会话没有组织，不能读写组织数据。");
            if (org == Global)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("会话组织不能是全局标记 *。");
            var enterprise = Normalize(enterpriseId);
            if (enterprise == Global)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("会话企业不能是全局标记 *。");
            return new OrgScope(false, org, enterprise);
        }

        /// <summary>共享表的读条件：本组织 + 全局；企业同理。系统会话为 null（不过滤）。</summary>
        public Expression<Func<T, bool>>? SharedFilter<T>() where T : IHasSharedOrg
        {
            if (IsSystem) return null;
            var org = Org;
            var enterprise = OwnEnterprise;
            var row = Expression.Parameter(typeof(T), "it");
            // 用参数类型上的属性，不用接口成员。子类 override 了 OrgId 时，接口成员对不上映射列，SQL 会写出 OrgId。
            Expression IsOrg(string value) => Equal(row, nameof(IHasSharedOrg.OrgId), value);
            Expression IsEnterprise(string value) => Equal(row, nameof(IHasSharedOrg.EnterpriseId), value);
            var body = enterprise == Global
                ? Expression.AndAlso(Expression.OrElse(IsOrg(org), IsOrg(Global)), IsEnterprise(Global))
                : Expression.AndAlso(
                    Expression.OrElse(IsOrg(org), IsOrg(Global)),
                    Expression.OrElse(IsEnterprise(enterprise), IsEnterprise(Global)));
            return Expression.Lambda<Func<T, bool>>(body, row);
        }

        /// <summary>
        /// 可写范围的条件（改删用）：用户会话只能动本组织 + 本企业的行，全局 * 行看得到但不能动。
        /// 系统会话、或实体不带组织列时返回 null（不加条件）。和 <see cref="IsOutside"/> 同一规则。
        /// </summary>
        public Expression<Func<T, bool>>? WritableFilter<T>()
        {
            if (IsSystem || !typeof(IHasSharedOrg).IsAssignableFrom(typeof(T)) && !typeof(IHasOrg).IsAssignableFrom(typeof(T)))
                return null;
            var row = Expression.Parameter(typeof(T), "it");
            var org = Expression.Equal(Expression.Property(row, nameof(IHasSharedOrg.OrgId)), Expression.Constant(Org, typeof(string)));
            var enterprise = Expression.Equal(Expression.Property(row, nameof(IHasSharedOrg.EnterpriseId)), Expression.Constant(OwnEnterprise, typeof(string)));
            return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(org, enterprise), row);
        }

        /// <summary>会话自己的企业；会话没有企业时就是全局 *（只看得到、只写得到企业为 * 的行）。</summary>
        public string OwnEnterprise => Enterprise ?? Global;

        /// <summary>
        /// 新行落组织：用户会话写会话的组织/企业，实体上带了别的值就拒绝；系统会话保留实体自带的值，空的补 *。
        /// </summary>
        public void StampNew(string? orgId, string? enterpriseId, Action<string, string> set, bool globalIsDefault = false)
        {
            if (IsSystem)
            {
                set(Normalize(orgId) ?? Global, Normalize(enterpriseId) ?? Global);
                return;
            }
            // 客户端给了别的组织/企业（包括 *）=> 拒绝，不悄悄改写
            // globalIsDefault：实体属性默认值就是 *（OrgEntity/SharedOrgEntity），用户会话下 * 只能是“没填”
            var org = Normalize(orgId);
            var enterprise = Normalize(enterpriseId);
            if (globalIsDefault && org == Global) org = null;
            if (globalIsDefault && enterprise == Global) enterprise = null;
            if (org != null && org != Org)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("不能把记录写到其他组织。");
            var own = Enterprise ?? Global;
            if (enterprise != null && enterprise != own)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("不能把记录写到其他企业。");
            set(Org, own);
        }

        /// <summary>
        /// 改删被拒时对外的唯一说法：不存在和越权用同一句，不泄露别的组织有没有这条记录。
        /// 真实原因只进审计日志。
        /// </summary>
        public const string NotFoundOrOutOfScopeMessage = ACLPlugins.Abstractions.Routing.ForbiddenException.OutOfScopeMessage;

        /// <summary>改删被拒（不存在或越权）时抛出的异常。</summary>
        public static ACLPlugins.Abstractions.Routing.ForbiddenException NotFoundOrOutOfScope() => ACLPlugins.Abstractions.Routing.ForbiddenException.OutOfScope();

        /// <summary>
        /// 行存在但不在调用方可写的组织/企业里（全局行对用户会话也算）。改、删路径共用这一个判断。
        /// </summary>
        public bool IsOutside(string? rowOrg, string? rowEnterprise)
        {
            if (IsSystem) return false;
            return Normalize(rowOrg) != Org || OrGlobal(rowEnterprise) != OwnEnterprise;
        }

        /// <summary>改删已有行：用户会话只能动本组织（本企业）的行，全局行只有系统会话能动。</summary>
        public void EnsureWritable(string? rowOrg, string? rowEnterprise)
        {
            if (IsOutside(rowOrg, rowEnterprise)) throw NotFoundOrOutOfScope();
        }

        /// <summary>
        /// 调用方显式要的组织/企业（列表查询参数等）：用户会话不能填（任何值都拒绝），读范围只来自会话。系统会话不限。
        /// </summary>
        public void EnsureRequested(string? orgId, string? enterpriseId)
        {
            if (IsSystem) return;
            // 用户会话的读范围只来自会话：客户端带了组织/企业（任何值，含 '*' 和自己的）一律拒绝
            if (Normalize(orgId) != null || Normalize(enterpriseId) != null)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("组织/企业由会话决定，查询里不能指定。");
        }

        /// <summary>行是否在读范围内（本组织/全局）。</summary>
        public bool CanRead(string? rowOrg, string? rowEnterprise)
        {
            if (IsSystem) return true;
            var org = Normalize(rowOrg);
            var enterprise = Normalize(rowEnterprise);
            return (org == Org || org == Global)
                   && (enterprise == OwnEnterprise || OrGlobal(enterprise) == Global);
        }

        /// <summary>
        /// 系统会话下按“发起人会话”收窄共享行的唯一判断（与 <see cref="SharedFilter{T}"/> 同一规则）：
        /// 组织为本组织或 *，且企业为本企业或 *（会话没有企业时只认 *）。
        /// 会话没有组织（后台任务等）时只认组织、企业都为 * 的全局行。
        /// 系统会话里绕过了查询过滤、又要按用户范围挑行的代码（模板、配置等）一律用它，不各自手写 OrgId == "*"。
        /// </summary>
        public static bool IsSharedRowVisibleTo(string? sessionOrg, string? sessionEnterprise, string? rowOrg, string? rowEnterprise)
        {
            var org = Normalize(sessionOrg);
            var enterprise = Normalize(sessionEnterprise);
            if (enterprise == Global) enterprise = null;
            if (org == null || org == Global)
            {
                var rowEnt = OrGlobal(rowEnterprise);
                return OrGlobal(rowOrg) == Global && (rowEnt == Global || (enterprise != null && rowEnt == enterprise));
            }
            return new OrgScope(false, org, enterprise).CanRead(rowOrg, rowEnterprise);
        }

        /// <summary>
        /// 同一规则的 SQL 条件版（推到数据库里执行）：会话有组织 => 与 <see cref="SharedFilter{T}"/> 相同；
        /// 会话没有组织 => 只要组织为 * 的行，企业为 * 或本企业。系统会话里按发起人筛选共享行时用它，再在内存里用 <see cref="IsSharedRowVisibleTo(string?, string?, string?, string?)"/> 二次复核。
        /// </summary>
        public static Expression<Func<T, bool>> SharedFilterFor<T>(string? sessionOrg, string? sessionEnterprise) where T : IHasSharedOrg
        {
            var org = Normalize(sessionOrg);
            var enterprise = Normalize(sessionEnterprise);
            if (enterprise == Global) enterprise = null;
            if (org == null || org == Global)
            {
                var row = Expression.Parameter(typeof(T), "it");
                Expression body = enterprise == null
                    ? Expression.AndAlso(Equal(row, nameof(IHasSharedOrg.OrgId), Global), Equal(row, nameof(IHasSharedOrg.EnterpriseId), Global))
                    : Expression.AndAlso(
                        Equal(row, nameof(IHasSharedOrg.OrgId), Global),
                        Expression.OrElse(
                            Equal(row, nameof(IHasSharedOrg.EnterpriseId), Global),
                            Equal(row, nameof(IHasSharedOrg.EnterpriseId), enterprise)));
                return Expression.Lambda<Func<T, bool>>(body, row);
            }
            return new OrgScope(false, org, enterprise).SharedFilter<T>()!;
        }

        /// <summary>按参数的运行时类型取属性。子类 override 后，nameof 才能对上实体映射里的那一列。</summary>
        private static BinaryExpression Equal(ParameterExpression row, string property, string value)
            => Expression.Equal(Expression.Property(row, property), Expression.Constant(value, typeof(string)));

        /// <summary>两个条件按 AND 合成一个（参数统一成第一个的），供仓储一次下推。</summary>
        public static Expression<Func<T, bool>> And<T>(Expression<Func<T, bool>> left, Expression<Func<T, bool>> right)
        {
            var body = new ReplaceParameter(right.Parameters[0], left.Parameters[0]).Visit(right.Body)!;
            return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(left.Body, body), left.Parameters[0]);
        }

        private sealed class ReplaceParameter : ExpressionVisitor
        {
            private readonly ParameterExpression _from;
            private readonly ParameterExpression _to;
            public ReplaceParameter(ParameterExpression from, ParameterExpression to) { _from = from; _to = to; }
            protected override Expression VisitParameter(ParameterExpression node) => node == _from ? _to : base.VisitParameter(node);
        }

        /// <summary>同上，取当前用户的组织/企业。</summary>
        public static bool IsSharedRowVisibleTo(ICurrentUserService? user, IHasSharedOrg row)
            => IsSharedRowVisibleTo(user?.OrgId, user?.EnterpriseId, row.OrgId, row.EnterpriseId);

        /// <summary>保存前规范化组织/企业值：空白一律视为全局 *。</summary>
        public static string OrGlobal(string? value) => Normalize(value) ?? Global;

        private static string? Normalize(string? value)
        {
            var text = value?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }
}
