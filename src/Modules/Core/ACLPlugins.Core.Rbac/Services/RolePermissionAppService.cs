using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    public sealed class RolePermissionAppService : IRolePermissionAppService
    {
        private readonly ISqlSugarClient _db;
        private readonly IRepository<SysPermGrant> _grants;
        private readonly IPermissionCatalog? _catalog;
        private readonly IPermissionImplications _implications;
        private readonly ICurrentUserService _currentUser;
        private readonly IUnitOfWorkManager _uow;
        private readonly IRbacAuditWriter _audit;

        public RolePermissionAppService(
            ISqlSugarClient db,
            ICurrentUserService currentUser,
            IRepository<SysPermGrant> grants,
            IUnitOfWorkManager uow,
            IRbacAuditWriter audit,
            IPermissionCatalog? catalog = null, IPermissionImplications? implications = null)
        {
            _db = db;
            _currentUser = currentUser;
            _grants = grants;
            _uow = uow;
            _audit = audit;
            _catalog = catalog;
            _implications = implications ?? new PermissionImplications();
        }

        public async Task<IReadOnlyList<PermissionCatalogNode>> GetPermissionTreeAsync(CancellationToken cancellationToken = default)
        {
            if (_catalog == null)
            {
                throw new InvalidOperationException("权限目录服务未注册（需要 Core.Foundation）");
            }

            return (await _catalog.GetTreeAsync()).ToList();
        }

        public async Task<IReadOnlyList<string>> GetRoleGrantsAsync(long roleId, CancellationToken cancellationToken = default)
        {
            return await _db.Queryable<SysPermGrant>()
                .Where(g => g.RoleId == roleId)
                .Select(g => g.PermissionCode)
                .ToListAsync();
        }

        public async Task<int> SaveRoleGrantsAsync(long roleId, IEnumerable<string> permissionCodes, CancellationToken cancellationToken = default)
        {
            var distinctCodes = permissionCodes
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .Select(c => c.Trim())
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

            foreach (var code in distinctCodes) SysPermGrantRules.ValidateDirectPermission(code);

            var existingGrants = await _db.Queryable<SysPermGrant>()
                .Where(g => g.RoleId == roleId)
                .ToListAsync();

            var existingMap = existingGrants.ToDictionary(g => g.PermissionCode, StringComparer.Ordinal);
            var toInsertCodes = distinctCodes.Where(c => !existingMap.ContainsKey(c)).ToList();
            var toDelete = existingGrants
                .Where(g => !distinctCodes.Contains(g.PermissionCode, StringComparer.Ordinal))
                .ToList();
            var toDeleteIds = toDelete.Select(g => g.Id).ToList();
            var removedCodes = toDelete.Select(g => g.PermissionCode).ToList();

            if (toInsertCodes.Count > 0 || toDeleteIds.Count > 0)
                await SysRoleRules.EnsureCanGrantAsync(_currentUser, _db, roleId, _implications.Expand(toInsertCodes).EffectiveCodes.ToList());

            await _uow.ExecuteTransactionAsync(async () =>
            {
                if (toDeleteIds.Count > 0)
                {
                    await _grants.HardDeleteAsync(g => toDeleteIds.Contains(g.Id));
                }

                if (toInsertCodes.Count > 0)
                {
                    var newGrants = toInsertCodes.Select(code => new SysPermGrant
                    {
                        Id = EntityRuntime.IdGenerator?.NewId<long>() ?? DateTime.UtcNow.Ticks,
                        RoleId = roleId,
                        PermissionCode = code
                    }).ToList();

                    await _grants.InsertManyAsync(newGrants);
                }

                await _audit.RecordRolePermissionsAsync(roleId, toInsertCodes, removedCodes, cancellationToken);
            }, typeof(SysPermGrant), typeof(SysRbacAuditLog));

            // 角色可能经直接分配或任意用户组到达用户，按全量失效
            _currentUser.InvalidatePermissions();
            return distinctCodes.Count;
        }
    }
}
