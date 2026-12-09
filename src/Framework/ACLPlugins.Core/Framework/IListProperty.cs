using System;

namespace ACLPlugins.Core.Framework
{
    public interface IListProperty : INonDatabaseProperty
    {
        Type ListEntityType { get; }

        /// <summary>
        /// 是否属于父实体的聚合子表。true：保存父实体时按提交内容对账增删改子表，并可按子表 Parent 外键做导航。
        /// false：只读关联列表（如 SysModule.PageViews 由扫描维护），
        /// 保存父实体时忽略提交的列表，也不建 ORM 导航；子表只能通过自己的接口维护。
        /// </summary>
        bool IsAggregate { get; }
    }

    public class ListProperty<TCollection> : Property<TCollection>, IListProperty where TCollection : class
    {
        public Type ListEntityType { get; }
        public NonDbPropertyKind NonDbKind => NonDbPropertyKind.ChildList;
        public bool IsAggregate { get; }

        internal ListProperty(Type ownerType, string name, PropertyMetadata<TCollection> metadata, Type listEntityType, bool isAggregate = true)
            : base(ownerType, name, metadata)
        {
            ListEntityType = listEntityType;
            IsAggregate = isAggregate;
        }
    }
}
