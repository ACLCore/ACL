using System.Linq;
using System.Text.RegularExpressions;
using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 组织页「用户」。成员关系的键是组织编码，页签带过来的是选中行的主键，这里先换成编码再查。
    /// 没有 OrgRowId 时不额外限制：这张表的默认查询还要给用户页「组织授权」按 UserId 用。
    /// </summary>
    public class SysOrgUserPageView : PageView<SysUserOrg>
    {
        /// <summary>选中组织的主键。不是成员表的列，由本页换成组织编码。</summary>
        public const string OrgRowParameter = "OrgRowId";

        private static readonly Regex OrgRowFilter = new(
            @"\bOrgRowId\s+eq\s+'?(?<id>\d+)'?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        protected override void OnGlobal()
        {
            View.ViewCode("SysOrgUser");
            View.Silent();
            View.DomainName("组织的用户");
            View.UseFilterParameter(OrgRowParameter);
        }

        protected override bool ShouldAddDefaultToolbar() => false;

        protected override void OnList()
        {
            View.OrderBy(p => p.UserId);
            View.BindProperty(p => p.UserCode).Header("用户账号").Readonly().Sortable(false);
            View.BindProperty(p => p.UserName).Header("用户姓名").Readonly().Sortable(false);
            View.BindProperty(p => p.IsOrgAdmin).Header("组织管理员").AsCheckbox().Readonly();
            View.BindProperty(p => p.IsDefault).Header("默认组织").AsCheckbox().Readonly();
        }

        protected override IQueryable<SysUserOrg> OnQuerying(IQueryable<SysUserOrg> query, string? filter, IServiceProvider sp)
        {
            if (!TryReadOrgRowId(filter, out var orgRowId))
                return query;
            var db = sp.GetService<ISqlSugarClient>();
            if (db == null)
                return query.Where(_ => false);
            var code = db.Queryable<SysOrg>()
                .Where(o => o.Id == orgRowId && o.IsDeleted == false)
                .Select(o => o.OrgCode)
                .ToList()
                .FirstOrDefault();
            if (string.IsNullOrWhiteSpace(code))
                return query.Where(_ => false);
            return query.Where(x => x.OrgId == code);
        }

        private static bool TryReadOrgRowId(string? filter, out long orgRowId)
        {
            orgRowId = 0;
            if (string.IsNullOrWhiteSpace(filter))
                return false;
            var match = OrgRowFilter.Match(filter);
            return match.Success && long.TryParse(match.Groups["id"].Value, out orgRowId) && orgRowId > 0;
        }
    }
}
