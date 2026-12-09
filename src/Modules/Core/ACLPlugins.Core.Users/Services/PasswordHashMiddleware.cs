using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Core.Users.Services.Identity;
using ACLPlugins.Core.Users.Services.Security;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>
    /// 带 <see cref="PasswordAttribute"/> 的字段：新增时把明文哈希成存储值并补 SecurityStamp；
    /// 修改时空值或已是哈希的值保留库里的密码，明文则按策略校验、写改密历史、换新 SecurityStamp。
    /// 不依赖具体实体 CLR 类型，软连接出来的重复实体同样生效。
    /// </summary>
    public sealed class PasswordHashMiddleware : ISaveMiddleware
    {
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Type, PropertyInfo[]> Cache = new();
        private readonly IPasswordPolicyProvider? _settings;

        public PasswordHashMiddleware(IPasswordPolicyProvider? settings = null)
        {
            _settings = settings;
        }

        public async Task InvokeAsync(SaveContext context, SaveDelegate next)
        {
            if (context.Action is DataAction.Insert or DataAction.Copy)
            {
                Apply(context.Entity, _settings == null ? null : await _settings.GetAsync());
                if (TryGetString(context.Entity, nameof(ACL.SharedEntities.SysUser.SecurityStamp)) is { Length: 0 } or null
                    && HasProperty(context.Entity, nameof(ACL.SharedEntities.SysUser.SecurityStamp)))
                    DirtyValue.Set(context.Entity, nameof(ACL.SharedEntities.SysUser.SecurityStamp), Guid.NewGuid().ToString("N"));
            }
            else if (context.Action == DataAction.Update)
            {
                await ApplyUpdateAsync(context, _settings == null ? null : await _settings.GetAsync());
            }

            await next(context);
        }

        /// <param name="policy">给了就按密码策略校验明文。</param>
        public static void Apply(object? entity, PasswordPolicy? policy = null)
        {
            if (entity == null) return;

            var changed = false;
            foreach (var prop in GetPasswordProperties(entity.GetType()))
            {
                var current = prop.GetValue(entity) as string;
                if (string.IsNullOrWhiteSpace(current))
                {
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请设置初始密码");
                }

                if (policy != null)
                {
                    var weakEx = policy.ValidateAsException(current);
                    if (weakEx != null) throw weakEx;
                }

                prop.SetValue(entity, PasswordHasher.HashPassword(current));
                changed = true;
            }

            if (changed && HasProperty(entity, nameof(ACL.SharedEntities.SysUser.PasswordChangedAt)))
                DirtyValue.Set(entity, nameof(ACL.SharedEntities.SysUser.PasswordChangedAt), DateTime.UtcNow);
        }

        private static async Task ApplyUpdateAsync(SaveContext context, PasswordPolicy? policy)
        {
            var entity = context.Entity;
            var props = GetPasswordProperties(entity.GetType());
            if (props.Length == 0) return;

            var stored = context.Original ?? await LoadStoredAsync(context);
            if (stored == null) return;

            var changed = false;
            foreach (var prop in props)
            {
                var incoming = prop.GetValue(entity) as string;
                var storedHash = TryGetString(stored, prop.Name);
                if (string.IsNullOrWhiteSpace(incoming) || string.Equals(incoming, storedHash, StringComparison.Ordinal))
                {
                    prop.SetValue(entity, storedHash);
                    continue;
                }

                if (policy != null)
                {
                    var weakEx = policy.ValidateAsException(incoming);
                    if (weakEx != null) throw weakEx;
                }

                var db = context.ServiceProvider.GetService<ISqlSugarClient>();
                if (db != null && entity is ManagedEntity managed && managed.GetId() is long userId)
                    await UserService.RecordPasswordHistoryAsync(db, userId, storedHash, DateTime.UtcNow);
                prop.SetValue(entity, PasswordHasher.HashPassword(incoming));
                changed = true;
            }

            if (changed)
            {
                if (HasProperty(entity, nameof(ACL.SharedEntities.SysUser.PasswordChangedAt)))
                    DirtyValue.Set(entity, nameof(ACL.SharedEntities.SysUser.PasswordChangedAt), DateTime.UtcNow);
                if (HasProperty(entity, nameof(ACL.SharedEntities.SysUser.SecurityStamp)))
                    DirtyValue.Set(entity, nameof(ACL.SharedEntities.SysUser.SecurityStamp), Guid.NewGuid().ToString("N"));
                return;
            }

            // 密码没改：安全戳和改密时间跟库里保持一致，不让表单带回来的旧值覆盖
            foreach (var name in new[] { nameof(ACL.SharedEntities.SysUser.SecurityStamp), nameof(ACL.SharedEntities.SysUser.PasswordChangedAt) })
            {
                if (!HasProperty(entity, name) || !HasProperty(stored, name)) continue;
                DirtyValue.Set(entity, name, entity.GetType().GetProperty(name)!.PropertyType == typeof(string)
                    ? TryGetString(stored, name)
                    : stored.GetType().GetProperty(name)!.GetValue(stored));
            }
        }

        private static async Task<object?> LoadStoredAsync(SaveContext context)
        {
            var db = context.ServiceProvider.GetService<ISqlSugarClient>();
            if (db == null || context.Entity is not ManagedEntity managed) return null;
            var id = managed.GetId();
            if (id == null || ManagedEntity.IsEmptyKey(id)) return null;
            if (context.Entity is ACL.SharedEntities.SysUser)
                return await db.Queryable<ACL.SharedEntities.SysUser>().InSingleAsync(id);
            var table = context.EntityType.GetCustomAttribute<System.ComponentModel.DataAnnotations.Schema.TableAttribute>()?.Name
                        ?? context.EntityType.Name;
            return await db.Queryable<dynamic>().AS(table).Where("Id = @id", new { id }).FirstAsync();
        }

        private static string? TryGetString(object entity, string name)
        {
            if (entity is System.Collections.Generic.IDictionary<string, object?> bag)
                return bag.TryGetValue(name, out var v) ? v?.ToString() : null;
            var prop = entity.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            return prop?.GetValue(entity)?.ToString();
        }

        private static bool HasProperty(object entity, string name)
            => entity is System.Collections.Generic.IDictionary<string, object?> bag
                ? bag.ContainsKey(name)
                : entity.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is { CanWrite: true };

        private static PropertyInfo[] GetPasswordProperties(Type type)
        {
            return Cache.GetOrAdd(type, static t => t
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.CanWrite && p.PropertyType == typeof(string)
                            && p.IsDefined(typeof(PasswordAttribute), inherit: true))
                .ToArray());
        }
    }
}
