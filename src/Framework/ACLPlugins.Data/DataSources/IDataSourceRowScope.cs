using System;
using System.Threading.Tasks;
using SqlSugar;

namespace ACLPlugins.UI.Definition.DataSources
{
    /// <summary>
    /// 选择弹窗的数据范围，与列表同一套实体行范围规则（如用户管理按组织）。
    /// 实现在数据层（按 IEntityRowFilter 合并），框架启动时登记。
    /// </summary>
    public interface IDataSourceRowScope
    {
        Task<ISugarQueryable<T>> ApplyAsync<T>(ISugarQueryable<T> query, IServiceProvider provider) where T : class, new();
    }
}
