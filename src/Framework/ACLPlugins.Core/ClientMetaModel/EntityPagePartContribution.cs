using System.Collections.Generic;

namespace ACLPlugins.UI.Definition.ClientMetaModel
{
    /// <summary>
    /// 业务插件往物料等记录页上挂的页签。
    /// 物料模块不引用品质、仓库；页签由各插件自己登记。
    /// </summary>
    public sealed class EntityPagePartContribution
    {
        /// <summary>被挂页签的实体短名，如 <c>MItem</c>。</summary>
        public required string HostEntityName { get; init; }

        /// <summary>槽名。宿主 <c>ContributedParts(slot)</c> 只合并同名贡献；默认 <c>default</c>。</summary>
        public string Slot { get; init; } = "default";

        /// <summary>页签标题。</summary>
        public required string Title { get; init; }

        /// <summary>目标 Part 页的 ViewCode。</summary>
        public required string ViewCode { get; init; }

        /// <summary>物料行上用来取记录 Id 的字段。一对一且主键相同的表用 <c>Id</c>。</summary>
        public string BindField { get; init; } = "Id";

        /// <summary>同槽内排序，升序。</summary>
        public int Order { get; init; }
    }

    /// <summary>
    /// 向指定实体的记录页贡献页签。在插件 <c>ConfigureServices</c> 中
    /// <c>AddSingleton&lt;IEntityPagePartContributor, T&gt;()</c>。
    /// 禁止两个实体映射同一张表；业务字段进自己的表，不要改物料列。
    /// </summary>
    public interface IEntityPagePartContributor
    {
        IEnumerable<EntityPagePartContribution> GetContributions();
    }
}
