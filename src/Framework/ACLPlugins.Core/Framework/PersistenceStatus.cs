namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 实体的保存与持久化状态
    /// </summary>
    public enum PersistenceStatus
    {
        /// <summary>新建（未保存到数据库）</summary>
        New = 0,
        /// <summary>已保存未修改</summary>
        Unchanged = 1,
        /// <summary>已修改</summary>
        Modified = 2,
        /// <summary>标记删除</summary>
        Deleted = 3,
        /// <summary>已保存（Unchanged 的同义词）</summary>
        Saved = 1
    }
}
