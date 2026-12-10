using System;
using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Abstractions;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Services;
using ACLPlugins.Security;

namespace ACLPlugins.Data;

/// <summary>
/// 写入数据库前，统一填写审计字段（创建/修改时间和操作人）、所属组织与软删除标记。
/// </summary>
public static class EntityWriteStamper
{
    public static bool TryMarkSoftDeleted<TEntity>(TEntity entity, ICurrentUserService? currentUser, DateTime utcNow)
    {
        if (!EntityDeleteBehavior.UsesSoftDelete(typeof(TEntity)))
            return false;
        if (entity is not ISoftDelete || entity is not ManagedEntity managed)
            return false;

        var props = ManagedPropertyRepository.Instance.GetProperties(typeof(TEntity));
        using (ManagedEntity.SuspendValidation())
        {
            SetManaged(managed, props, nameof(ISoftDelete.IsDeleted), true);
            SetUpdatedFields(managed, props, currentUser, utcNow);
        }

        return true;
    }

    public static void StampCreatedAudit<TEntity>(TEntity entity, ICurrentUserService? currentUser, DateTime utcNow, bool keepEntityOrg = false)
    {
        if (entity is not ManagedEntity managed)
            return;

        var props = ManagedPropertyRepository.Instance.GetProperties(typeof(TEntity));
        using (ManagedEntity.SuspendValidation())
        {
            SetManaged(managed, props, "CreatedAt", utcNow);
            if (!string.IsNullOrEmpty(currentUser?.UserId))
                SetManaged(managed, props, "CreatedBy", currentUser.UserId);
            if (!keepEntityOrg)
                StampOrg(managed, props, currentUser);
        }
    }

    public static void StampUpdatedAudit<TEntity>(ManagedEntity managed, ICurrentUserService? currentUser, DateTime utcNow)
    {
        var props = ManagedPropertyRepository.Instance.GetProperties(typeof(TEntity));
        using (ManagedEntity.SuspendValidation())
        {
            SetUpdatedFields(managed, props, currentUser, utcNow);
        }
    }

    private static void SetUpdatedFields(ManagedEntity managed, IReadOnlyList<IManagedProperty> props, ICurrentUserService? currentUser, DateTime utcNow)
    {
        SetManaged(managed, props, "UpdatedAt", utcNow);
        if (!string.IsNullOrEmpty(currentUser?.UserId))
            SetManaged(managed, props, "UpdatedBy", currentUser.UserId);
    }

    /// <summary>新行的组织/企业一律由 <see cref="OrgScope"/> 决定。</summary>
    private static void StampOrg(ManagedEntity managed, IReadOnlyList<IManagedProperty> props, ICurrentUserService? currentUser)
    {
        if (managed is not IHasOrg and not IHasSharedOrg)
            return;

        var current = managed is IHasOrg o
            ? (o.OrgId, o.EnterpriseId)
            : (((IHasSharedOrg)managed).OrgId, ((IHasSharedOrg)managed).EnterpriseId);

        OrgScope.For(currentUser).StampNew(current.Item1, current.Item2, (orgId, enterpriseId) =>
        {
            EnsureFits(orgId, nameof(IHasOrg.OrgId));
            EnsureFits(enterpriseId, nameof(IHasOrg.EnterpriseId));
            SetManaged(managed, props, nameof(IHasOrg.OrgId), orgId);
            SetManaged(managed, props, nameof(IHasOrg.EnterpriseId), enterpriseId);
        }, globalIsDefault: true);
    }

    private static void EnsureFits(string value, string name)
    {
        if (value.Length > IHasOrg.MaxLength)
            throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("{0} 最长 {1} 位。", name, IHasOrg.MaxLength);
    }

    private static void SetManaged(ManagedEntity entity, IReadOnlyList<IManagedProperty> props, string name, object? value)
    {
        var property = props.FirstOrDefault(p => p.Name == name);
        if (property != null)
            entity.SetPropertyValue(property, value);
    }
}
