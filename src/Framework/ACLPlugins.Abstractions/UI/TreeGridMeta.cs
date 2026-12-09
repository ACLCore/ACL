namespace ACLPlugins.UI.Definition.ClientMetaModel
{
    /// <summary>
    /// 实体列表树形表格 (TreeGrid) 配置元数据。
    /// 列表与选择弹窗共用：驱动表格自身以树行呈现。
    /// </summary>
    public class TreeGridMeta
    {
        public bool Enabled { get; set; } = true;
        public string ParentField { get; set; } = "parentId";
        public string RowField { get; set; } = "id";
        public string ChildrenField { get; set; } = "children";
        /// <summary>根节点父标识（默认 "0"）。由前端入表前归一为 null，不会原样传给 vxe。</summary>
        public string RootParentValue { get; set; } = "0";
        public bool Transform { get; set; } = true;
        public bool ExpandAll { get; set; } = false;
        public bool Line { get; set; } = true;
        public int Indent { get; set; } = 16;
        public bool Accordion { get; set; } = false;
        public bool Reserve { get; set; } = true;
        public string? TreeNodeProperty { get; set; }
        public bool ShowPager { get; set; } = false;
        public int TreePageSize { get; set; } = 5000;
    }

}
