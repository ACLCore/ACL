using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Operations.Utils;
using ACLPlugins.Data.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ACLPlugins.Data.Operations.Pipeline
{
    internal static class RowScope
    {
        internal const string OutOfScopeMessage = ACLPlugins.Abstractions.Routing.ForbiddenException.OutOfScopeMessage;
    }

    /// <summary>
    /// 所有写入管道的第一个中间件：改/删前原行必须在当前用户范围内（组织过滤 + 行过滤），
    /// 新值写完也必须仍在范围内。单条保存、批量、删除、导入、子表都经过这里。
    /// </summary>
    internal sealed class RowScopeMiddleware<T> : ISaveMiddleware where T : ManagedEntity, new()
    {
        internal const string OutOfScopeMessage = RowScope.OutOfScopeMessage;

        /// <summary>
        /// 范围卡口 → 实体自带规则 → 插件登记的中间件 → 写库 → 保存后观察者。
        /// 观察者这一步是管道自带的，不靠容器登记：从哪个容器拿到的 DataOperations 都会调用。
        /// </summary>
        public static IEnumerable<ISaveMiddleware> WithRegistered(IServiceProvider sp)
        {
            IEnumerable<ISaveMiddleware> registered;
            try { registered = sp.GetServices<ISaveMiddleware>(); }
            catch { registered = Enumerable.Empty<ISaveMiddleware>(); }
            return new ISaveMiddleware[] { new RowScopeMiddleware<T>(), BusinessRulesMiddleware.Instance }
                .Concat(registered)
                .Append(EntitySavedObserverMiddleware.Instance);
        }

        public async Task InvokeAsync(SaveContext context, SaveDelegate next)
        {
            if (context.Entity is not T entity || DataAuthContext.IsLoadAll)
            {
                await next(context);
                return;
            }

            var sp = context.ServiceProvider;
            if (context.Action is DataAction.Update or DataAction.Delete)
            {
                if (context.Original is not T original)
                    throw new InvalidOperationException("Update and delete must reach the row-scope gate with the original row loaded.");
                if (!await EntityRowFilters.AllowsAsync(original, sp))
                    throw ACLPlugins.Abstractions.Routing.ForbiddenException.OutOfScope();
            }

            if (context.Action != DataAction.Delete && !await EntityRowFilters.AllowsNewValueAsync(entity, sp))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("保存后的数据不在你的数据范围内。");

            await next(context);
        }

        /// <summary>主键对应的行是否存在（清掉全部过滤器，只用来区分“不存在”和“不在范围内”）。</summary>
        public static async Task<bool> ExistsIgnoringFiltersAsync(IServiceProvider sp, object id)
        {
            if (!typeof(IHasOrg).IsAssignableFrom(typeof(T)) && !typeof(IHasSharedOrg).IsAssignableFrom(typeof(T))) return false;
            var rootDb = sp.GetService<ISqlSugarClient>();
            if (rootDb == null) return false;
            var db = SqlSugarDbRouter.Resolve(rootDb, typeof(T));
            return await ACLPlugins.Security.OrgScopeQueries.ExistsInAnyOrgAsync<T>(db, id);
        }

    }
}
