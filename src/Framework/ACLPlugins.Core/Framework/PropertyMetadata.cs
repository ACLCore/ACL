using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 属性元数据容器
    /// </summary>
    /// <typeparam name="T">属性值类型</typeparam>
    public class PropertyMetadata<T>
    {
        /// <summary>
        /// 默认值，当字典中未设值时将返回此值以节省内存
        /// </summary>
        public T DefaultValue { get; set; }

        /// <summary>
        /// 标识属性是否只读，只读属性无法通过 SetProperty 修改
        /// </summary>
        public bool IsReadOnly { get; set; }

        /// <summary>
        /// 属性变更的回调钩子。当属性值发生变化时立即被触发。
        /// 参数: (Entity实体对象, 旧值, 新值)
        /// </summary>
        public Action<ManagedEntity, T, T> PropertyChangedCallBack { get; set; }

        /// <summary>
        /// 纯虚拟扩展属性的取值委托。若设值，说明该属性不存储任何数据。
        /// </summary>
        public Func<ManagedEntity, T> ExtensionGetter { get; set; }
    }
}
