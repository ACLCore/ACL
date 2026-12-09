namespace ACLPlugins.UI.Definition
{
    /// <summary>
    /// 控制字段在前端的渲染可见性
    /// </summary>
    public enum ViewVisibility
    {
        /// <summary>
        /// 在列表和详情表单中都显示
        /// </summary>
        All = 0,
        
        /// <summary>
        /// 仅在数据表格列表中显示
        /// </summary>
        ListOnly = 1,
        
        /// <summary>
        /// 仅在详情表单中显示
        /// </summary>
        DetailOnly = 2,
        
        /// <summary>
        /// 彻底隐藏（不渲染）
        /// </summary>
        Hidden = 3
    }
}