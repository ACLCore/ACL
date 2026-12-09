using ACLPlugins.Abstractions.Reflection;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data.Validation;
using System;
using System.Collections.Concurrent;

namespace ACLPlugins.Data.Operations.Services
{
    /// <summary>
    /// 解析实体对应的 <see cref="PageView{T}"/>，供保存管道、导入校验与查询钩子使用。
    /// 未配置 PageView 时校验回落到 <see cref="EntityRuleFactory"/> 的特性规则。
    /// </summary>
    public class PageViewResolver
    {
        /// <summary>
        /// 实体类型 → PageView 类型（不可变元数据）。只缓存类型，不缓存实例：PageView 持有请求的 ServiceProvider，
        /// 每次解析新建实例并用当前请求初始化，并发请求互不串容器。null 表示该实体没有 PageView。
        /// </summary>
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Type, Type?> _cache = new();

        /// <summary>Shell / 插件热重载后清空缓存。</summary>
        public static void ClearCache() => _cache.Clear();

        public PageView<T>? Resolve<T>(IServiceProvider serviceProvider) where T : ManagedEntity
            => Resolve<T>(serviceProvider, null);

        public PageView<T>? Resolve<T>(IServiceProvider serviceProvider, string? viewCode) where T : ManagedEntity
        {
            if (serviceProvider == null) throw new ArgumentNullException(nameof(serviceProvider));

            if (!string.IsNullOrWhiteSpace(viewCode))
            {
                var typed = PageViewLocator.FindConfigType(viewCode);
                if (typed != null && typeof(PageView<T>).IsAssignableFrom(typed))
                {
                    var keyed = (PageView<T>?)Activator.CreateInstance(typed);
                    keyed?.Initialize(serviceProvider);
                    return keyed;
                }
            }

            var pageViewType = _cache.GetOrAdd(typeof(T), static entityType => FindPageViewType(entityType));
            if (pageViewType == null)
                return null;

            var pageView = (PageView<T>?)Activator.CreateInstance(pageViewType);
            pageView?.Initialize(serviceProvider);
            return pageView;
        }

        /// <summary>
        /// Resolve the CLR entity owned by the requested page before dispatching a generic gateway operation.
        /// Shared-source copies have the same full name but are not interchangeable generic arguments.
        /// </summary>
        public Type ResolveEntityType(string entityName, string? viewCode = null)
        {
            var registered = EntityRegistry.GetEntityType(entityName)
                ?? throw new InvalidOperationException($"Entity {entityName} is not registered.");
            // Without an explicit page, the current registry owns entity dispatch.
            if (string.IsNullOrWhiteSpace(viewCode)) return registered;
            var config = PageViewLocator.FindConfigType(viewCode);
            for (var current = config; current != null; current = current.BaseType)
            {
                if (!current.IsGenericType || current.GetGenericTypeDefinition() != typeof(PageView<>)) continue;
                var entity = current.GetGenericArguments()[0];
                if (!string.Equals(entity.FullName, registered.FullName, StringComparison.Ordinal))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("视图与查询实体不匹配。");
                return entity;
            }
            return registered;
        }

        private static Type? FindPageViewType(Type entityType)
        {
            var pageViewBaseType = typeof(PageView<>).MakeGenericType(entityType);
            var expectedName = entityType.Name + "PageView";
            Type? found = null;
            var bestScore = -1;

            foreach (var t in PluginAssemblyCatalog.EnumerateTypes())
            {
                if (t.IsAbstract || !pageViewBaseType.IsAssignableFrom(t))
                    continue;

                var score = 0;
                if (!t.IsNested) score += 2;
                if (string.Equals(t.Name, expectedName, StringComparison.Ordinal)) score += 4;
                if (score <= bestScore)
                    continue;

                bestScore = score;
                found = t;
            }
            return found;
        }

        public void ValidateOrThrow<T>(PageView<T>? pageView, T entity) where T : ManagedEntity
        {
            if (entity == null) return;

            var result = ValidateCore(pageView, entity);
            if (!result.IsValid)
                throw new EntityValidationException(string.Join("\n", result.Errors), result.FieldErrors);
        }

        public string? ValidateToError<T>(PageView<T>? pageView, T entity) where T : ManagedEntity
        {
            if (entity == null) return null;

            var result = ValidateCore(pageView, entity);
            return result.IsValid ? null : string.Join("\n", result.Errors);
        }

        private static ValidationResult ValidateCore<T>(PageView<T>? pageView, T entity)
            where T : ManagedEntity
        {
            return pageView != null
                ? pageView.Validate(entity)
                : EntityRuleFactory.GetAttributeRuleSet(entity.GetType()).Validate(entity);
        }

        public void ThrowFriendlyIfUniqueViolation(Exception ex)
        {
            var msg = ex.Message + (ex.InnerException?.Message ?? "");
            if (msg.Contains("UNIQUE constraint") || msg.Contains("Duplicate entry") || msg.Contains("IX_") || msg.Contains("duplicate key"))
            {
                throw new ACLPlugins.Abstractions.Routing.DuplicateException("系统检测到数据冲突，您提交的数据（如编号或名称）可能已被他人占用，请检查后重试！");
            }
        }
    }
}
