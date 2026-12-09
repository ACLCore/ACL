using System;
using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Dialects;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Data.Services
{
    /// <summary>
    /// 数据库客户端的唯一来源，宿主与插件 Shell 共用。每个作用域一个 <see cref="SqlSugarClient"/>。
    /// </summary>
    public sealed class SqlSugarClientFactory
    {
        private readonly IReadOnlyList<SqlSugar.ConnectionConfig> _configs;

        /// <param name="configs">第一条是默认库。</param>
        public SqlSugarClientFactory(IReadOnlyList<SqlSugar.ConnectionConfig> configs)
        {
            _configs = configs;
            using var client = NewClient();
            foreach (var cfg in _configs)
            {
                var connection = client.GetConnection(cfg.ConfigId);
                foreach (var sql in SqlDialectFactory.For(cfg.DbType).DatabaseSettings)
                    connection.Ado.ExecuteCommand(sql);
            }
        }

        /// <summary>
        /// 只带软删过滤、不带会话过滤的客户端，给 workerId 租约等宿主基础设施用。
        /// 不是线程安全的，调用方负责释放。
        /// </summary>
        public SqlSugarClient CreateInfrastructureClient() => CreateSoftDeleteClient();

        /// <summary>作用域内的 <see cref="ISqlSugarClient"/>，按当前身份加组织过滤。</summary>
        public static ISqlSugarClient CreateForScope(IServiceProvider services)
        {
            // 先取得 workerId 租约才允许写入
            _ = services.GetRequiredService<IIdGenerator>();
            return SqlSugarQueryFilters.ApplyForPrincipal(
                services.GetRequiredService<SqlSugarClientFactory>().CreateSoftDeleteClient(),
                services.GetService<ICurrentPrincipalAccessor>()?.Principal,
                services.GetRequiredService<IFilterExpressionSelector>());
        }

        private SqlSugarClient CreateSoftDeleteClient()
        {
            var client = NewClient();
            foreach (var cfg in _configs)
                client.GetConnection(cfg.ConfigId).QueryFilter.AddTableFilter<ISoftDelete>(it => it.IsDeleted == false);
            return client;
        }

        // client.Aop 的赋值写在连接配置上，每个客户端要有自己的一份
        private SqlSugarClient NewClient() => new(_configs.Select(UtilMethods.CopyConfig).ToList());
    }
}
