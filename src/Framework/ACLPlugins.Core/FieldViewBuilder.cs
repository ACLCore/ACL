using System;

namespace ACLPlugins.UI.Definition
{
    /// <summary>
    /// 提供 Fluent API (流式接口) 用于配置字段的 UI 规则
    /// </summary>
    public class FieldViewBuilder
    {
        private readonly FieldViewMetadata _metadata;

        public FieldViewBuilder(string propertyName)
        {
            _metadata = new FieldViewMetadata { PropertyName = propertyName };
        }

        public FieldViewMetadata Build() => _metadata;

        /// <summary>
        /// 设置前端显示的中文标签
        /// </summary>
        public FieldViewBuilder HasLabel(string label)
        {
            _metadata.Label = label;
            return this;
        }

        /// <summary>
        /// 控制显示位置
        /// </summary>
        public FieldViewBuilder Show(ViewVisibility visibility)
        {
            _metadata.Visibility = visibility;
            return this;
        }

        /// <summary>
        /// 将字段设置为必填（前端加红星并拦截）
        /// </summary>
        public FieldViewBuilder Required()
        {
            _metadata.IsRequired = true;
            return this;
        }

        /// <summary>
        /// 将字段设置为只读
        /// </summary>
        public FieldViewBuilder Readonly()
        {
            _metadata.IsReadonly = true;
            return this;
        }

        /// <summary>
        /// 使用数值输入框组件渲染
        /// </summary>
        public FieldViewBuilder UseNumberInput()
        {
            _metadata.ComponentType = "Number";
            return this;
        }

        /// <summary>
        /// 使用开关组件渲染
        /// </summary>
        public FieldViewBuilder UseSwitch()
        {
            _metadata.ComponentType = "Switch";
            return this;
        }
    }
}