namespace ACLPlugins.Core.Components
{
    /// <summary>
    /// Blazor AclTable 列定义（底层对接 Vue AclTable / vxe-table）。
    /// </summary>
    public class AclTableColumn
    {
        public string? Field { get; set; }
        public string? Title { get; set; }
        public string? Type { get; set; }
        public string? Template { get; set; }
        public int? Width { get; set; }
        public int? MinWidth { get; set; }
        public bool? Sortable { get; set; }
        public bool? Readonly { get; set; }
        public string? Align { get; set; }
        public string? Placeholder { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
        public string? ClassName { get; set; }
        public string? CellComponent { get; set; }
        public List<AclTableOption>? Options { get; set; }
        public List<AclTableActionButton>? Actions { get; set; }
        public string? Tooltip { get; set; }
        public string? Info { get => Tooltip; set => Tooltip = value; }
        public string? InfoPlacement { get; set; } = "top";
        /// <summary>标记当前列为树形展开列（承载折叠三角图标与层级缩进）</summary>
        public bool? TreeNode { get; set; }
    }

    /// <summary>
    /// Blazor AclTable 树形表格配置。
    /// RootParentValue 由 AclTable 入表前归一，不会原样下发给 vxe-table。
    /// </summary>
    public class AclTableTreeConfig
    {
        /// <summary>树子节点字段名（嵌套结构模式使用），默认 "children"</summary>
        public string ChildrenField { get; set; } = "children";

        /// <summary>是否开启平铺扁平结构转树模式（当数据表通过 parentId 关联时设为 true）</summary>
        public bool Transform { get; set; } = false;

        /// <summary>行主键字段名，未指定时默认继承 AclTable 的 KeyField (默认 "id")</summary>
        public string? RowField { get; set; }

        /// <summary>父节点标识字段名（Transform 为 true 时生效），默认 "parentId"</summary>
        public string ParentField { get; set; } = "parentId";

        /// <summary>根节点父标识值（默认 "0"；入表前按字符串匹配后归一为 null）</summary>
        public string RootParentValue { get; set; } = "0";

        /// <summary>初始化时是否默认展开所有节点</summary>
        public bool ExpandAll { get; set; } = false;

        /// <summary>是否显示树层级连接线（下发 vxe 时映射为 showLine）</summary>
        public bool Line { get; set; } = true;

        /// <summary>层级缩进量（像素），统一为 16px</summary>
        public int Indent { get; set; } = 16;

        /// <summary>手风琴模式（同一层级仅允许同时展开一个节点）</summary>
        public bool Accordion { get; set; } = false;

        /// <summary>刷新数据后是否保留节点的展开/折叠状态</summary>
        public bool Reserve { get; set; } = true;
    }

    /// <summary>
    /// 树节点折叠/展开事件载荷。
    /// </summary>
    public sealed class AclTreeExpandEvent
    {
        public bool Expanded { get; set; }
        public string RowJson { get; set; } = "{}";
    }

    public class AclTableOption
    {
        public string Label { get; set; } = "";
        public object? Value { get; set; }

        public AclTableOption() { }

        public AclTableOption(string label, object? value)
        {
            Label = label;
            Value = value;
        }
    }

    public class AclTableActionButton
    {
        public string Action { get; set; } = "";
        public string? Text { get; set; }
        public string? Type { get; set; }
        public string? DisableCondition { get; set; }
    }

    public sealed class AclCellChangeEvent
    {
        public string Field { get; set; } = "";
        public string RowJson { get; set; } = "{}";
        public object? Value { get; set; }
        public int RowIndex { get; set; }
    }

    public sealed class AclRowActionEvent
    {
        public string Action { get; set; } = "";
        public string RowJson { get; set; } = "{}";
        public int RowIndex { get; set; }
    }

    public sealed class AclSortEvent
    {
        public string Field { get; set; } = "";
        public string Order { get; set; } = "";
    }

    public sealed class AclPageChangeEvent
    {
        public int CurrentPage { get; set; }
        public int PageSize { get; set; }
    }

    public sealed class AclRowDragEvent
    {
        public string RowsJson { get; set; } = "[]";
    }
}
