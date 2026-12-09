namespace ACLPlugins.UI.Definition
{
    /// <summary>
    /// 承载前端 UI 渲染所需的纯数据结构（最终将被序列化为 JSON Schema 吐给 Vue）
    /// </summary>
    public class FieldViewMetadata
    {
        public string PropertyName { get; set; } = string.Empty;
        
        /// <summary>
        /// UI 上显示的中文标签
        /// </summary>
        public string Label { get; set; } = string.Empty;
        
        /// <summary>
        /// 控制显示位置
        /// </summary>
        public ViewVisibility Visibility { get; set; } = ViewVisibility.All;

        /// <summary>
        /// 是否只读
        /// </summary>
        public bool IsReadonly { get; set; } = false;

        /// <summary>
        /// 前端表单的必填红星和校验
        /// </summary>
        public bool IsRequired { get; set; } = false;

        /// <summary>
        /// 渲染的组件类型 (如 Text, Number, Switch, Select 等)
        /// </summary>
        public string ComponentType { get; set; } = "Text";
    }
}