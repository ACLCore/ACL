using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;

namespace ACLPlugins.Material.Services
{
    /// <summary>
    /// 自定义属性只给人看、给人打。编码不能撞物料列，也不能拿去当算法/筛选字段名。
    /// </summary>
    public static class MItemPropertyDefinitionRules
    {
        private static readonly HashSet<string> ReservedCodes = BuildReserved();

        public static Task OnSavingAsync(MItemPropertyDefinition entity, DataAction action, IServiceProvider sp)
        {
            if (action == DataAction.Delete)
                return Task.CompletedTask;

            Normalize(entity);
            Validate(entity);
            return Task.CompletedTask;
        }

        public static void Normalize(MItemPropertyDefinition entity)
        {
            if (entity.Code != null)
                entity.Code = entity.Code.Trim();
            if (entity.Name != null)
                entity.Name = entity.Name.Trim();
        }

        public static void Validate(MItemPropertyDefinition entity)
        {
            if (string.IsNullOrWhiteSpace(entity.Code))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("属性编码不能为空。");

            if (ReservedCodes.Contains(entity.Code))
            {
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(
                    $"「{entity.Code}」是物料或业务字段，不能做成自定义属性。自定义属性只用于显示和打印，不能用来筛选或计算。");
            }
        }

        private static HashSet<string> BuildReserved()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in typeof(MItem).GetProperties().Select(p => p.Name))
                set.Add(name);
            foreach (var extra in new[]
            {
                "Qty", "Quantity", "Stock", "Inventory", "Warehouse", "BOM",
                "SafetyStock", "DefaultWarehouse", "InspectionCycle", "InspectionCycleDays",
                "NeedProcessInspect", "NeedIncomingInspect", "Lot", "Batch"
            })
            {
                set.Add(extra);
            }
            return set;
        }
    }
}
