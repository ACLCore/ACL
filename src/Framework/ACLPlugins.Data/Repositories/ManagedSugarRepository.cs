using ACLPlugins.Core.Framework;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using SqlSugar;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 基于 SqlSugar 的托管实体仓储基类。
    /// 强制接管查询操作，在查询装配期间开启 <see cref="ManagedEntity.SuspendTracking"/>，
    /// 确保 ORM 装配过程完全静默（不触发校验规则，不标记脏数据）。
    /// </summary>
    /// <typeparam name="T">托管实体类型</typeparam>
    public class ManagedSugarRepository<T> : SimpleClient<T> where T : class, new()
    {
        public ManagedSugarRepository(ISqlSugarClient context) : base(context)
        {
        }

        public override List<T> GetList()
        {
            using (ManagedEntity.SuspendTracking())
            {
                return base.GetList();
            }
        }

        public override List<T> GetList(Expression<Func<T, bool>> whereExpression)
        {
            using (ManagedEntity.SuspendTracking())
            {
                return base.GetList(whereExpression);
            }
        }

        public override T GetById(dynamic id)
        {
            using (ManagedEntity.SuspendTracking())
            {
                return base.GetById((object)id);
            }
        }

        public override T GetFirst(Expression<Func<T, bool>> whereExpression)
        {
            using (ManagedEntity.SuspendTracking())
            {
                return base.GetFirst(whereExpression);
            }
        }

        // 可以根据需要继续 override SqlSugar 的其他常用查询方法...
    }
}
