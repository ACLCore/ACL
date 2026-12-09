using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 基于 <see cref="IOrgMembershipGuard"/> 的选人范围。
    /// 平台管理员可管理全局账号；其他用户按当前组织成员资格及管理范围选人。
    /// </summary>
    public sealed class UserPickScope : IUserPickScope
    {
        private readonly IOrgMembershipGuard? _guard;
        private readonly ICurrentUserService? _currentUser;
        private IReadOnlyCollection<long>? _pickable;
        private bool? _enforceSave;
        private bool _loaded;

        public UserPickScope(IOrgMembershipGuard? guard = null, ICurrentUserService? currentUser = null)
        {
            _guard = guard;
            _currentUser = currentUser;
        }

        public async Task<IReadOnlyCollection<long>?> GetPickableUserIdsAsync()
        {
            await EnsureLoadedAsync();
            return _pickable;
        }

        public async Task<bool> MustEnforceManageOnSaveAsync()
        {
            await EnsureLoadedAsync();
            return _enforceSave == true;
        }

        private (string?, string?, long, object?) _context;
        private async Task EnsureLoadedAsync()
        {
            var key = (_currentUser?.UserId, _currentUser?.OrgId,
                ACLPlugins.Abstractions.Security.AuthorizationChanges.Generation,
                ACLPlugins.Abstractions.Security.AuthorizationOperation.Current);
            if (_context != key) { _context = key; _loaded = false; }
            if (_loaded) return;

            IOrgMembershipGuard? guard;
            try
            {
                guard = OrgMembershipGuards.Require(_guard, _currentUser);
            }
            catch (InvalidOperationException)
            {
                // 无守卫且非全局管理员：Lookup 看不到人，保存一律要拦
                _pickable = Array.Empty<long>();
                _enforceSave = true;
                _loaded = true;
                return;
            }

            if (guard == null)
            {
                // Require 在全局管理员且无守卫时返回 null = 不受限
                _pickable = null;
                _enforceSave = false;
                _loaded = true;
                return;
            }

            var orgs = await guard.GetManagedOrgCodesAsync();
            if (orgs == null)
            {
                _pickable = null;
                _enforceSave = false;
            }
            else if (orgs.Count == 0)
            {
                // “全部数据”不等于跨组织；普通用户的候选集始终受当前组织限制。
                _pickable = await guard.GetSessionUserIdsAsync();
                _enforceSave = true;
            }
            else
            {
                _pickable = await guard.GetManagedUserIdsAsync() ?? Array.Empty<long>();
                _enforceSave = true;
            }

            _loaded = true;
        }
    }
}
