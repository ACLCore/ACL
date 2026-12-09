using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Operations.Utils;
using ACLPlugins.Data.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ACLPlugins.Data.Operations.Services
{
    /// <summary>
    /// 批量保存数据规范器：
    /// 核心规则：无有效主键 (Id == 0) 的实体统一作为 Insert 持久化，防止错误执行全局 WHERE Id=0 广播更新。
    /// </summary>
    public static class BatchSaveNormalizer
    {
        public static void Normalize<T>(BatchSaveDto<T> dto)
        {
            if (dto == null || dto.Updates == null || dto.Updates.Count == 0) return;

            var unassignedEntities = dto.Updates
                .Where(x => Convert.ToInt64(EntityIdHelper.GetIdValue(x!) ?? 0L) == 0L)
                .ToList();

            if (unassignedEntities.Count > 0)
            {
                dto.Inserts ??= new List<T>();
                dto.Inserts.AddRange(unassignedEntities);
                dto.Updates.RemoveAll(x => Convert.ToInt64(EntityIdHelper.GetIdValue(x!) ?? 0L) == 0L);
            }
        }
    }
}
