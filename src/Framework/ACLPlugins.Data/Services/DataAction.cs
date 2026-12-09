namespace ACLPlugins.Data
{
    /// <summary>
    /// 数据操作类型。用于 <see cref="PageView{TEntity}"/> 的生命周期钩子中区分当前操作的语义。
    /// </summary>
    public enum DataAction
    {
        /// <summary>新增</summary>
        Insert,

        /// <summary>修改</summary>
        Update,

        /// <summary>删除</summary>
        Delete,

        /// <summary>复制新增（由已有记录克隆而来，持久化时按新增处理）</summary>
        Copy
    }
}
