using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac.Commands;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// 用户组成员（组详情页签）。保存规则见 <see cref="SysUserGroupMemberRules"/>。
    /// </summary>
    public class SysUserGroupMemberPageView : PageView<SysUserGroupMember>
    {
        private static readonly Regex GroupFilter = new(@"\bGroupId\s+eq\s+'?(\d+)'?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex KeywordFilter = new(@"contains\(\s*UserName\s*,\s*'([^']*)'\s*\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        protected override void OnGlobal()
        {
            View.DomainName("组员");
            View.ShowQueryInChildTab();

            View.ConfigureToolbar(toolbar =>
            {
                // 加成员走框架查找弹窗多选。已在组内的人仍列出，勾上且不能取消。
                toolbar.AddCommand<AddGroupMembersHandler>().BindDataSource("UserGroup.Members").RequireParent();
                toolbar.AddCommand<SetGroupOwnerHandler>();
                toolbar.AddCommand<UnsetGroupOwnerHandler>();
                toolbar.AddDeleteCommand();
                // 新增（含弹窗多选）、删除都先只改表格，点「保存」才提交
                toolbar.AddSaveCommand();
            });
        }

        protected override void OnQuery()
        {
            View.BindProperty(p => p.UserName).Header("工号/姓名").SearchLike().EnableSearchOnEnter();
        }

        protected override void OnList()
        {
            View.BindProperty(p => p.UserCode).Header("工号").Readonly().Sortable(false);
            View.BindProperty(p => p.UserName).Header("姓名").Readonly().Sortable(false);
            View.BindProperty(p => p.MemberType).Header("组员类型").AsDropdown().Readonly().Sortable(false);
            View.BindProperty(p => p.UserOrgIds).Header("所属组织").Readonly().Sortable(false);
            View.BindProperty(p => p.CreatedAt).Header("加入时间").AsDateTime().Readonly();
        }

        protected override void OnDetails()
        {
            View.BindProperty(p => p.UserCode).Header("工号").Readonly();
            View.BindProperty(p => p.UserName).Header("姓名").Readonly();
        }

        /// <summary>
        /// 组内按工号或姓名搜索。工号、姓名不在成员表上，按关键字先查出匹配的用户再取本组成员；
        /// 没有关键字时交回默认查询。
        /// </summary>
        protected override async Task<List<SysUserGroupMember>?> FetchDataAsync(string? filter, IServiceProvider sp)
        {
            if (string.IsNullOrWhiteSpace(filter)) return null;
            var keywordMatch = KeywordFilter.Match(filter);
            if (!keywordMatch.Success) return null;

            var keyword = keywordMatch.Groups[1].Value.Replace("''", "'").Trim();
            var groupMatch = GroupFilter.Match(filter);
            if (!groupMatch.Success || !long.TryParse(groupMatch.Groups[1].Value, out var groupId)) return new List<SysUserGroupMember>();

            var db = sp.GetRequiredService<ISqlSugarClient>();
            var query = db.Queryable<SysUserGroupMember>()
                .InnerJoin<SysUser>((m, u) => m.UserId == u.Id)
                .Where((m, u) => m.GroupId == groupId && m.IsDeleted == false && u.IsDeleted == false);
            if (keyword.Length > 0)
            {
                query = query.Where((m, u) => u.UserCode.Contains(keyword) || u.UserName.Contains(keyword));
            }
            return await query.OrderBy((m, u) => u.UserCode).Select((m, u) => m).ToListAsync();
        }

        /// <summary>所属组织名称不是单路径投影，整页一次装配。</summary>
        protected override async Task OnFetchedAsync(IReadOnlyList<SysUserGroupMember> items, IServiceProvider sp)
        {
            if (items.Count == 0) return;
            var userIds = items.Select(m => m.UserId).Distinct().ToList();
            var orgs = await sp.GetRequiredService<IUserGroupAppService>().LoadUserOrgNamesAsync(userIds);
            foreach (var member in items)
                member.UserOrgIds = orgs.TryGetValue(member.UserId, out var name) ? name : string.Empty;
        }
    }
}
