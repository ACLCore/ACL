using ACLPlugins.Core.Framework.Validation;
using System;
using System.Threading.Tasks;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACL.SharedEntities
{
    /// <summary>物料主数据保存规则。库存、收发、BOM 不在这里。</summary>
    public static class MItemRules
    {
        public static async Task OnSavingAsync(MItem entity, DataAction action, IServiceProvider sp)
        {
            if (action == DataAction.Delete)
                return;

            Normalize(entity);
            if (action is DataAction.Insert or DataAction.Copy)
                ApplyInsertDefaults(entity);
            Validate(entity);
            await ValidateCategoryAsync(entity, sp.GetRequiredService<IRepository<MItemCategory>>());
        }

        public static void Normalize(MItem entity)
        {
            entity.Code = entity.Code?.Trim() ?? "";
            entity.Name = entity.Name?.Trim() ?? "";
            entity.UnitCode = entity.UnitCode?.Trim() ?? "";
            if (entity.ErpCode != null)
                entity.ErpCode = entity.ErpCode.Trim();
            if (entity.Specification != null)
                entity.Specification = entity.Specification.Trim();
            if (entity.Model != null)
                entity.Model = entity.Model.Trim();
            if (entity.Color != null)
                entity.Color = entity.Color.Trim();
            if (entity.DrawingNo != null)
                entity.DrawingNo = entity.DrawingNo.Trim();
            if (entity.ShortDescription != null)
                entity.ShortDescription = entity.ShortDescription.Trim();
            if (entity.EnglishDescription != null)
                entity.EnglishDescription = entity.EnglishDescription.Trim();
            if (entity.GoodsBarcode != null)
                entity.GoodsBarcode = entity.GoodsBarcode.Trim();
        }

        public static void ApplyInsertDefaults(MItem entity)
        {
            if (entity.ItemSourceType == null)
            {
                entity.ItemSourceType = entity.Type is MItemType.Product or MItemType.SemiFinished
                    ? MItemSourceType.SelfMade
                    : MItemSourceType.Outsourcing;
            }

            SyncSourceFlags(entity);

            var isFinished = entity.Type is MItemType.Product or MItemType.SemiFinished;
            if (!isFinished && entity.IsPurchase && !entity.NeedIncomingInspect && !entity.NeedTracing && !entity.LotControl)
                entity.NeedIncomingInspect = true;
        }

        public static void SyncSourceFlags(MItem entity)
        {
            switch (entity.ItemSourceType)
            {
                case MItemSourceType.Outsourcing:
                    entity.IsPurchase = true;
                    entity.IsManufacture = false;
                    break;
                case MItemSourceType.SelfMade:
                    entity.IsPurchase = false;
                    entity.IsManufacture = true;
                    break;
                case MItemSourceType.OutMade:
                    entity.IsPurchase = true;
                    entity.IsManufacture = false;
                    break;
            }
        }

        public static void Validate(MItem entity)
        {
            if (entity.ItemSourceType == null)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择来源类型。");

            SyncSourceFlags(entity);

            CommonValueRules.EnsurePrecision(entity.Precision);
            if (entity.ShelfLifeDays is < 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("保质期不能为负数。");
            if (entity.PurchaseLeadTime is < 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("采购提前期不能为负数。");
            if (entity.MinPackingQty is <= 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("最小包装数必须大于 0。");
            if (entity.PurchaseUnitRatio <= 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("采购换算比必须大于 0。");
            if (string.IsNullOrWhiteSpace(entity.PurchaseUnit))
                entity.PurchaseUnitRatio = 1m;
            if (entity.Length is < 0 || entity.Width is < 0 || entity.Height is < 0
                || entity.Volume is < 0 || entity.Weight is < 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("长宽高、体积、重量不能为负数。");
            if (!entity.IsPurchase && !entity.IsManufacture)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("来源类型无效。");
            if (entity.NeedIncomingInspect && !entity.IsPurchase)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("来料检验仅适用于外购或外协件。");
        }

        public static async Task ValidateCategoryAsync(MItem entity, IRepository<MItemCategory> categories)
        {
            if (entity.CategoryId is null or 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择物料分类。");

            var category = await categories.FindAsync(entity.CategoryId.Value);
            if (category == null || category.IsDeleted)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("物料分类不存在或已删除。");
            if (!category.IsEnabled)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"分类「{category.Code}」已停用，不能使用。");
            if (!category.IsLeaf)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"分类「{category.Code}」不是末级，请选择小类。");
            if (category.ItemType != null && category.ItemType != entity.Type)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"分类「{category.Code}」适用于{DisplayType(category.ItemType.Value)}，与当前物料类型不一致。");
        }

        public static async Task EnsureCategoryUnusedAsync(MItemCategory category, IRepository<MItem> items)
        {
            var count = await items.GetCountAsync(x => x.CategoryId == category.Id);
            if (count > 0)
                throw new ACLPlugins.Abstractions.Routing.ConflictException($"分类「{category.Code}」已被 {count} 条物料引用，不能删除。请先调整物料分类或停用该分类。");
        }

        private static string DisplayType(MItemType type) => type switch
        {
            MItemType.Product => "成品",
            MItemType.SemiFinished => "半成品",
            MItemType.Raw => "原材料",
            _ => type.ToString()
        };
    }
}
