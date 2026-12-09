using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 层级分类节点。ParentId=0 为该层级分类下的根；可拖拽改父级与同级顺序。
    /// </summary>
    [Table("SYS_TAXONOMY_TERM")]
    [BusinessRules(typeof(TaxonomyTermRules))]
    public partial class TaxonomyTerm : BaseEntity, ITreeHierarchyEntity
    {
        [ParentId]
        [Required]
        [Display(Name = "层级分类")]
        [NotDuplicate(Group = "TaxonomyCode")]
        public partial long TaxonomyId { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(40)]
        [Display(Name = "层级代码")]
        [NotDuplicate(Group = "TaxonomyCode", ErrorMessage = "同一层级分类下层级代码不能重复")]
        public partial string Code { get; set; }

        [ManagedProperty(DefaultValue = "")]
        [Required]
        [MaxLength(100)]
        [Display(Name = "层级名称")]
        public partial string Name { get; set; }

        /// <summary>根节点为 0，对齐 Cascader / TreeGrid RootParentValue。</summary>
        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "上级层级")]
        public partial long ParentId { get; set; }

        [ManagedProperty(DefaultValue = 1)]
        [Display(Name = "层级序列")]
        public partial int Level { get; set; }

        [ManagedProperty(DefaultValue = "/")]
        [MaxLength(500)]
        [Display(Name = "物化路径")]
        public partial string IdPath { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否末级")]
        public partial bool IsLeaf { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "排序号")]
        public partial int SortOrder { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        [MaxLength(500)]
        [Display(Name = "说明")]
        public partial string? Description { get; set; }
    }

    public static class TaxonomyTermRules
    {
        public static Task OnSavingAsync(TaxonomyTerm entity, DataAction action, IServiceProvider sp)
            => TaxonomyTermTreeRules.ApplyOnSaveAsync(
                entity,
                action,
                sp.GetRequiredService<IRepository<TaxonomyTerm>>());
    }

    /// <summary>术语树：ParentId=0 为根；拖拽改父后通过 <see cref="TreePathMaintenance"/> 重写 IdPath / Level / IsLeaf。</summary>
    public static class TaxonomyTermTreeRules
    {
        public const long RootParentId = TreePathMaintenance.RootParentId;

        public static void EnsureId(TaxonomyTerm entity) => TreePathMaintenance.EnsureId(entity);

        public static string PathOf(TaxonomyTerm term) => TreePathMaintenance.PathOf(term);

        public static string BuildIdPath(long id, TaxonomyTerm? parent) => TreePathMaintenance.BuildIdPath(id, parent);

        /// <summary>从根到叶按 Name 拼路径，默认分隔符与 Cascader 一致。</summary>
        public static string FormatPath(IEnumerable<TaxonomyTerm> chain, string separator = " / ")
            => string.Join(separator, chain.Select(t => t.Name));

        public static async Task ApplyOnSaveAsync(
            TaxonomyTerm entity,
            DataAction action,
            IRepository<TaxonomyTerm> terms)
        {
            if (action == DataAction.Delete)
            {
                await ApplyOnDeleteAsync(entity, terms);
                return;
            }

            if (entity.Code != null)
                entity.Code = entity.Code.Trim();
            if (entity.Name != null)
                entity.Name = entity.Name.Trim();

            TreePathMaintenance.EnsureId(entity);

            TaxonomyTerm? current = action == DataAction.Update
                ? await terms.FindAsync(entity.Id)
                : null;
            TreePathMaintenance.KeepStoredParentIfNotSent(entity, current);

            if (entity.TaxonomyId <= 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("节点必须归属一个层级分类。");

            if (entity.ParentId == entity.Id)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("不能将节点挂到自己下面。");

            TaxonomyTerm? parent = null;
            if (entity.ParentId > 0)
            {
                parent = await terms.FindAsync(entity.ParentId);
                if (parent == null || parent.IsDeleted)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("上级层级不存在或已删除。");
                if (parent.TaxonomyId != entity.TaxonomyId)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("上级层级必须属于同一层级分类。");
                if (!parent.IsEnabled && entity.IsEnabled)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"上级层级「{parent.Code}」已停用。");
                if (TreePathMaintenance.IsAncestorPath(PathOf(parent), entity.Id))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("不能将节点挂到自己的子孙节点下面。");
            }

            await TreePathMaintenance.ApplyHierarchyAsync(
                entity, current, parent, action, terms,
                scopePredicate: t => t.TaxonomyId == entity.TaxonomyId);
        }

        private static async Task ApplyOnDeleteAsync(TaxonomyTerm entity, IRepository<TaxonomyTerm> terms)
        {
            var childCount = await terms.GetCountAsync(t => t.ParentId == entity.Id);
            if (childCount > 0)
                throw new ACLPlugins.Abstractions.Routing.ConflictException($"不允许删除，[{entity.Code}]存在下级层级节点。");

            var parentId = entity.ParentId;
            if (parentId == 0 && entity.Id > 0)
                parentId = (await terms.FindAsync(entity.Id))?.ParentId ?? 0;

            if (parentId > 0)
                await TreePathMaintenance.RefreshLeafAsync(parentId, terms, excludeId: entity.Id);
        }
    }
}
