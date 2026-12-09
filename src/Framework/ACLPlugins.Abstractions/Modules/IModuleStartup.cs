using System;
using ACLPlugins.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Abstractions
{
    /// <summary>
    /// 模块/插件启动配置接口。
    /// 支持服务依赖注入、顺序控制 (Order) 与运行时初始化。
    /// </summary>
    public interface IModuleStartup
    {
        /// <summary>
        /// 模块启动优先级（数字越小越优先执行，默认 0）
        /// </summary>
        int Order => 0;

        /// <summary>
        /// 注册 DI 服务（在容器构建前调用）
        /// </summary>
        void ConfigureServices(IServiceCollection services);

        /// <summary>
        /// 运行时初始化（在容器构建后调用，如建表、种子数据等）
        /// </summary>
        void Configure(IServiceProvider serviceProvider);
    }
}
