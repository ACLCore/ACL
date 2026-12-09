using ACLPlugins.Data.Dialects;
using ACLPlugins.UI.Definition.DataSources;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Services;
using ACLPlugins.Data.Validation;
using ACLPlugins.Security;
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace ACLPlugins.Data
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// 从 IConfiguration 中读取 ConnectionConfigs 配置并注册 SqlSugar（严格校验，无隐式默认值）。
        /// 每个客户端都带上列表里的全部连接，供 DatabaseAttribute.ConfigId 解析。
        /// </summary>
        public static IServiceCollection AddGlobalSqlSugarClient(this IServiceCollection services, IConfiguration configuration)
        {
            SqlDialectFactory.UseIdentifierCase(SqlDialectFactory.ParseIdentifierCase(configuration["Database:IdentifierCase"]));

            var configSection = configuration.GetSection("ConnectionConfigs");
            if (!configSection.Exists())
            {
                throw new InvalidOperationException("[数据库配置错误] appsettings.json 中缺少 'ConnectionConfigs' 配置节点。");
            }

            var slowSqlThresholdMs = configuration.GetValue(SqlExecutionLog.SlowSqlThresholdKey, SqlExecutionLog.DefaultSlowSqlThresholdMs);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var configs = new List<SqlSugar.ConnectionConfig>();
            var hasDefault = false;

            foreach (var child in configSection.GetChildren())
            {
                var configId = child["ConfigId"];
                if (string.IsNullOrWhiteSpace(configId))
                {
                    throw new InvalidOperationException("[数据库配置错误] ConnectionConfigs 中存在缺少 ConfigId 的项。");
                }

                if (!seen.Add(configId))
                {
                    throw new InvalidOperationException($"[数据库配置错误] ConfigId '{configId}' 重复。");
                }

                if (IsDefaultConfigId(configId))
                    hasDefault = true;

                var connectionString = child["ConnectionString"];
                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    throw new InvalidOperationException($"[数据库配置错误] '{configId}' 的 ConnectionString 不能为空。");
                }

                var dbTypeStr = child["DbType"];
                if (string.IsNullOrWhiteSpace(dbTypeStr) || !Enum.TryParse<SqlSugar.DbType>(dbTypeStr, true, out var dbType))
                {
                    throw new InvalidOperationException($"[数据库配置错误] '{configId}' 的 DbType '{dbTypeStr}' 无效或未指定（可选值如 SqlServer, MySql, Sqlite, PostgreSQL 等）。");
                }

                var autoClose = true;
                if (bool.TryParse(child["IsAutoCloseConnection"], out var parsedAutoClose))
                    autoClose = parsedAutoClose;

                EnsureSqliteDirectory(dbType, connectionString);
                configs.Add(ConnectionConfigFactory.Create(configId, connectionString, dbType, autoClose, slowSqlThresholdMs));
            }

            if (!hasDefault)
            {
                throw new InvalidOperationException("[数据库配置错误] appsettings.json 的 'ConnectionConfigs' 列表中缺少 ConfigId 为 'DefaultConnection' 的数据库配置。");
            }

            // 第一条是无 DatabaseAttribute 实体的默认连接
            var defaultIndex = configs.FindIndex(c => IsDefaultConfigId(c.ConfigId));
            if (defaultIndex > 0)
            {
                var def = configs[defaultIndex];
                configs.RemoveAt(defaultIndex);
                configs.Insert(0, def);
            }

            // workerId 在启动时解析并登记租约：缺失、越界、与同库活着的实例冲突都在发出第一个 Id 前失败
            var workerId = WorkerIdLease.ParseConfigured(configuration[WorkerIdLease.ConfigKey]);
            // 租约用自己的客户端；容器先释放租约，再释放客户端
            services.AddSingleton(sp => new WorkerIdLeaseClient(sp.GetRequiredService<SqlSugarClientFactory>().CreateInfrastructureClient()));
            services.AddSingleton<WorkerIdLease>(sp => WorkerIdLease.Acquire(sp.GetRequiredService<WorkerIdLeaseClient>().Db, workerId));
            return services.RegisterSqlSugar(configs,
                sp => new SnowflakeIdGenerator(workerId, sp.GetRequiredService<WorkerIdLease>()));
        }

        /// <summary>
        /// 在依赖注入中注册全局单例的 SqlSugar 客户端（单库，ConfigId = DefaultConnection）。
        /// </summary>
        public static IServiceCollection AddGlobalSqlSugarClient(this IServiceCollection services, string connectionString, SqlSugar.DbType dbType = SqlSugar.DbType.Sqlite, long workerId = 0)
        {
            EnsureSqliteDirectory(dbType, connectionString);
            // 单连接入口（工具、嵌入式单进程）：没有配置可读，workerId 由调用方显式给出
            return services.RegisterSqlSugar(new List<SqlSugar.ConnectionConfig>
            {
                ConnectionConfigFactory.Create("DefaultConnection", connectionString, dbType, isAutoClose: true, SqlExecutionLog.DefaultSlowSqlThresholdMs)
            }, _ => new SnowflakeIdGenerator(workerId));
        }

        private static IServiceCollection RegisterSqlSugar(this IServiceCollection services, List<SqlSugar.ConnectionConfig> configs,
            Func<IServiceProvider, SnowflakeIdGenerator> idGeneratorFactory)
        {
            // 插件 Shell 桥接宿主的这个工厂
            services.AddSingleton(_ => new SqlSugarClientFactory(configs));
            services.AddSingleton(idGeneratorFactory);
            // 容器释放时把进程级生成器还回去。测试进程会反复建宿主，不能把已释放租约的生成器留在 EntityRuntime 上。
            services.AddSingleton(sp => new EntityRuntimeIdSlot(sp.GetRequiredService<SnowflakeIdGenerator>()));
            services.AddSingleton<IIdGenerator>(sp =>
            {
                _ = sp.GetRequiredService<EntityRuntimeIdSlot>();
                return sp.GetRequiredService<SnowflakeIdGenerator>();
            });

            services.TryAddSingleton<IFilterExpressionSelector>(LoadAllFilterExpressionSelector.Instance);
            return services.AddDataSessionServices();
        }

        /// <summary>
        /// 一个作用域的数据访问：客户端、工作单元、仓储、行范围、数据引擎。宿主和插件 Shell 都调这里。
        /// </summary>
        public static IServiceCollection AddDataSessionServices(this IServiceCollection services)
        {
            services.AddScoped<ISqlSugarClient>(SqlSugarClientFactory.CreateForScope);
            services.AddScoped<IDbContext, SqlSugarDbContext>();
            services.AddScoped<IEntityLazyLoader, SqlSugarLazyLoader>();
            services.AddScoped<IUnitOfWorkManager, UnitOfWorkManager>();
            services.AddScoped(typeof(IUnitOfWork<>), typeof(SqlSugarUnitOfWork<>));
            services.AddScoped(typeof(IRepository<>), typeof(SqlSugarRepository<>));
            services.AddRowScopeServices();
            services.AddScoped<Operations.DataOperations>();
            return services;
        }

        /// <summary>
        /// 行范围服务：组织节点开放泛型过滤器 + 选择弹窗的范围规则。
        /// Host 和插件 Shell 各有一个容器，仓储在哪个容器里解析，就要在哪个容器里注册这两项，
        /// 两边都调这里，避免一边漏掉（Shell 漏掉时树形保存批量改下级、删除都不查范围）。
        /// 模块自己登记的封闭泛型过滤器（如 UserAdminRowFilter）由模块 ConfigureServices 注册到 Shell。
        /// </summary>
        public static IServiceCollection AddRowScopeServices(this IServiceCollection services)
        {
            // 开放泛型对所有实体都能解析到，仓储据此判断容器有没有漏注册行范围
            services.AddScoped(typeof(ACLPlugins.Data.Security.IEntityRowFilter<>), typeof(ACLPlugins.Data.Security.OrganizationNodeRowFilter<>));
            // 无状态，调用时传入当前作用域的 IServiceProvider
            services.AddSingleton<ACLPlugins.UI.Definition.DataSources.IDataSourceRowScope, ACLPlugins.Data.Security.DataSourceRowScope>();
            return services;
        }

        private static bool IsDefaultConfigId(object? configId)
            => string.Equals(configId?.ToString(), "DefaultConnection", StringComparison.OrdinalIgnoreCase);

        private static void EnsureSqliteDirectory(SqlSugar.DbType dbType, string connectionString)
        {
            if (dbType != SqlSugar.DbType.Sqlite) return;

            var match = System.Text.RegularExpressions.Regex.Match(
                connectionString,
                @"(?:Data\s*Source|DataSource)\s*=\s*([^;]+)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!match.Success) return;

            string dbFilePath = match.Groups[1].Value.Trim();
            string? relativeDir = Path.GetDirectoryName(dbFilePath);
            if (string.IsNullOrEmpty(relativeDir)) return;

            if (!Path.IsPathRooted(dbFilePath))
            {
                string currentDir = Path.Combine(Directory.GetCurrentDirectory(), relativeDir);
                if (!Directory.Exists(currentDir))
                    Directory.CreateDirectory(currentDir);

                string baseDir = Path.Combine(AppContext.BaseDirectory, relativeDir);
                if (!Directory.Exists(baseDir))
                    Directory.CreateDirectory(baseDir);
            }
            else if (!Directory.Exists(relativeDir))
            {
                Directory.CreateDirectory(relativeDir);
            }
        }

        private sealed class WorkerIdLeaseClient(SqlSugarClient db) : IDisposable
        {
            public SqlSugarClient Db { get; } = db;
            public void Dispose() => Db.Dispose();
        }

        /// <summary>
        /// 把本次容器的 Id 生成器放到 <see cref="EntityRuntime"/>，容器释放时还原。
        /// 还原不到可用的上一个生成器时，换一个不带租约的生成器，避免测试进程接着用已释放的租约。
        /// </summary>
        private sealed class EntityRuntimeIdSlot : IDisposable
        {
            private readonly IIdGenerator _current;
            private readonly IIdGenerator? _previous;

            public EntityRuntimeIdSlot(IIdGenerator current)
            {
                _current = current;
                _previous = EntityRuntime.IdGenerator;
                EntityRuntime.IdGenerator = current;
            }

            public void Dispose()
            {
                if (!ReferenceEquals(EntityRuntime.IdGenerator, _current)) return;
                EntityRuntime.IdGenerator = _previous ?? new SnowflakeIdGenerator(0);
            }
        }
    }
}
