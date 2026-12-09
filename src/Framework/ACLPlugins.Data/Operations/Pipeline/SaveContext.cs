using ACLPlugins.Core.Framework;
using System;
using System.Collections.Generic;

namespace ACLPlugins.Data.Operations.Pipeline
{
    /// <summary>
    /// 保存管道上下文。
    /// 作为管道中每个中间件共享的数据载体，贯穿整个保存生命周期。
    /// </summary>
    public class SaveContext
    {
        /// <summary>
        /// 当前正在保存的实体实例。
        /// </summary>
        public object Entity { get; set; } = null!;

        /// <summary>
        /// 实体的运行时类型（如 typeof(Supplier)）。
        /// </summary>
        public Type EntityType { get; set; } = null!;

        /// <summary>
        /// 保存动作：Insert / Update / Delete / Copy。
        /// </summary>
        public DataAction Action { get; set; }

        /// <summary>
        /// 改/删前库里的原行（含已软删行，已带组织过滤）。新增时为 null。
        /// 管道第一个中间件会在缺失时补上，后面的中间件可以直接比较新旧值。
        /// </summary>
        public object? Original { get; set; }

        /// <summary>
        /// DI 服务提供者，中间件可用此获取任意容器服务。
        /// </summary>
        public IServiceProvider ServiceProvider { get; set; } = null!;

        /// <summary>
        /// 可扩展属性包，中间件之间可通过此传递自定义数据。
        /// 例如：审计日志中间件可存入操作人信息，供后续中间件读取。
        /// </summary>
        public Dictionary<string, object> Items { get; } = new();
    }
}
