using System.Collections.Generic;

namespace ACLPlugins.UI.Definition
{
    /// <summary>
    /// 元数据驱动 UI 引擎的核心基类（原 EntityViewConfig）。
    /// 业务插件中的配置类继承此基类，用于为指定的实体 T 声明前端渲染规则（网格列布局）。
    /// </summary>
    public abstract class EntityGridLayout<T>
    {
        /// <summary>
        /// 提供给子类使用的 Fluent 配置入口
        /// </summary>
        protected EntityViewBuilder<T> View { get; } = new EntityViewBuilder<T>();

        /// <summary>
        /// 子类必须实现此方法以配置字段
        /// </summary>
        protected abstract void ConfigGrid();

        /// <summary>
        /// 框架内部调用：执行配置并获取最终的 Schema 列表
        /// </summary>
        public List<FieldViewMetadata> GetGridSchema()
        {
            ConfigGrid();
            return View.BuildSchema();
        }
    }
}