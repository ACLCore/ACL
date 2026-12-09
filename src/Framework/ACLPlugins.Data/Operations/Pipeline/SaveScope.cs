using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ACLPlugins.Data.Operations.Pipeline
{
    /// <summary>
    /// 同一次整单保存里刚插入的主表 Id。子行写入时主表还没有关联数据（如新用户还没有所属组织），
    /// 子行规则据此跳过"能否管这条主记录"的检查，由主表的 OnAggregateSavedAsync 在子表写完后把关。
    /// 按请求容器区分。
    /// </summary>
    public static class SaveScope
    {
        private static readonly ConditionalWeakTable<IServiceProvider, HashSet<object>> NewRoots = new();

        public static void MarkNew(IServiceProvider sp, object id)
        {
            var set = NewRoots.GetOrCreateValue(sp);
            lock (set) set.Add(id);
        }

        public static void ClearNew(IServiceProvider sp, object id)
        {
            if (!NewRoots.TryGetValue(sp, out var set)) return;
            bool empty;
            lock (set) { set.Remove(id); empty = set.Count == 0; }
            if (empty) NewRoots.Remove(sp);
        }

        public static bool IsNew(IServiceProvider sp, object id)
        {
            if (!NewRoots.TryGetValue(sp, out var set)) return false;
            lock (set) return set.Contains(id);
        }
    }
}
