using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 实体托管属性注册器。
    /// </summary>
    /// <typeparam name="TEntity">实体类型</typeparam>
    public static class P<TEntity> where TEntity : ManagedEntity
    {
        /// <summary>
        /// 注册本表的数据库列属性。
        /// </summary>
        public static Property<TProperty> Register<TProperty>(
            Expression<Func<TEntity, TProperty>> propertyExp,
            PropertyMetadata<TProperty> metadata = null)
        {
            string propertyName = GetPropertyName(propertyExp);
            var property = new Property<TProperty>(typeof(TEntity), propertyName, metadata);
            ManagedPropertyRepository.Instance.RegisterProperty(property);
            return property;
        }

        /// <summary>
        /// 注册带有状态变更回调的本表属性。
        /// </summary>
        public static Property<TProperty> Register<TProperty>(
            Expression<Func<TEntity, TProperty>> propertyExp,
            Action<ManagedEntity, TProperty, TProperty> changedCallBack)
        {
            return Register(propertyExp, new PropertyMetadata<TProperty>
            {
                PropertyChangedCallBack = changedCallBack
            });
        }

        /// <summary>
        /// 注册外键 Id 属性（<see cref="ReferenceType.Parent"/> 表示主从父表外键，<see cref="ReferenceType.Normal"/> 表示普通外部引用）。
        /// </summary>
        public static RefIdProperty<TProperty> RegisterRefId<TProperty>(
            Expression<Func<TEntity, TProperty>> propertyExp,
            ReferenceType referenceType = ReferenceType.Normal,
            PropertyMetadata<TProperty> metadata = null)
        {
            string propertyName = GetPropertyName(propertyExp);
            var property = new RefIdProperty<TProperty>(typeof(TEntity), propertyName, metadata ?? new PropertyMetadata<TProperty>(), referenceType);
            ManagedPropertyRepository.Instance.RegisterProperty(property);
            return property;
        }

        /// <summary>
        /// 注册引用实体属性（N:1 或 1:1）。
        /// </summary>
        public static RefEntityProperty<TRefEntity> RegisterRef<TRefEntity>(
            Expression<Func<TEntity, TRefEntity>> propertyExp,
            IRefIdProperty refIdProperty)
            where TRefEntity : class
        {
            string propertyName = GetPropertyName(propertyExp);
            var property = new RefEntityProperty<TRefEntity>(typeof(TEntity), propertyName, new PropertyMetadata<TRefEntity>(), typeof(TRefEntity), refIdProperty);
            ManagedPropertyRepository.Instance.RegisterProperty(property);
            return property;
        }

        /// <summary>
        /// 注册引用实体上的跨表属性（可多跳，如 <c>e =&gt; e.Material.Unit.Name</c>）。
        /// 读管道自动装载，支持列表展示、筛选、排序、关键字搜索与导出（设计决定 0003）。
        /// </summary>
        public static RefProperty<TProperty> RegisterRefProperty<TProperty>(
            Expression<Func<TEntity, TProperty>> propertyExp,
            Expression<Func<TEntity, TProperty>> pathExp)
        {
            string propertyName = GetPropertyName(propertyExp);
            var (path, leaf) = ParsePath(pathExp);
            var metadata = new PropertyMetadata<TProperty> { IsReadOnly = true };
            if (typeof(TProperty) == typeof(string))
                metadata.DefaultValue = (TProperty)(object)string.Empty;

            var property = new RefProperty<TProperty>(typeof(TEntity), propertyName, metadata, path, leaf);
            ManagedPropertyRepository.Instance.RegisterProperty(property);
            return property;
        }

        /// <summary>
        /// 注册 1:N 从属子表集合。
        /// </summary>
        public static ListProperty<List<TChildEntity>> RegisterChildren<TChildEntity>(
            Expression<Func<TEntity, List<TChildEntity>>> propertyExp)
            where TChildEntity : ManagedEntity
        {
            string propertyName = GetPropertyName(propertyExp);
            var property = new ListProperty<List<TChildEntity>>(typeof(TEntity), propertyName, new PropertyMetadata<List<TChildEntity>>(), typeof(TChildEntity));
            ManagedPropertyRepository.Instance.RegisterProperty(property);
            return property;
        }

        /// <summary>
        /// 注册只读关联列表：页面可作为子页签展示，但保存父实体时不对账该子表。
        /// </summary>
        public static ListProperty<List<TChildEntity>> RegisterNavigationList<TChildEntity>(
            Expression<Func<TEntity, List<TChildEntity>>> propertyExp)
            where TChildEntity : ManagedEntity
        {
            string propertyName = GetPropertyName(propertyExp);
            var property = new ListProperty<List<TChildEntity>>(typeof(TEntity), propertyName, new PropertyMetadata<List<TChildEntity>>(), typeof(TChildEntity), isAggregate: false);
            ManagedPropertyRepository.Instance.RegisterProperty(property);
            return property;
        }

        /// <summary>
        /// 注册本行计算属性（只依赖本行字段或已声明的 <see cref="RegisterRefProperty{TProperty}"/> 字段）。
        /// </summary>
        public static ComputedProperty<TProperty> RegisterComputed<TProperty>(
            Expression<Func<TEntity, TProperty>> propertyExp,
            Func<TEntity, TProperty> computeFunc)
        {
            string propertyName = GetPropertyName(propertyExp);
            var metadata = new PropertyMetadata<TProperty>
            {
                IsReadOnly = true,
                ExtensionGetter = e => computeFunc((TEntity)e)
            };
            var property = new ComputedProperty<TProperty>(typeof(TEntity), propertyName, metadata);
            ManagedPropertyRepository.Instance.RegisterProperty(property);
            return property;
        }

        private static (IReadOnlyList<IRefEntityProperty> Path, IManagedProperty Leaf) ParsePath<TProperty>(
            Expression<Func<TEntity, TProperty>> pathExp)
        {
            var members = new List<MemberExpression>();
            Expression? body = pathExp.Body;
            while (body is UnaryExpression unary &&
                   (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.ConvertChecked))
                body = unary.Operand;

            while (body is MemberExpression member)
            {
                members.Add(member);
                body = member.Expression;
            }

            if (body is not ParameterExpression || members.Count < 2)
                throw new ArgumentException(
                    $"RegisterRefProperty 路径须形如 e => e.Material.Unit.Name（至少一跳导航 + 末端列），实际：{pathExp}");

            members.Reverse();
            Type current = typeof(TEntity);
            var path = new List<IRefEntityProperty>(members.Count - 1);

            for (int i = 0; i < members.Count - 1; i++)
            {
                string stepName = members[i].Member.Name;
                var nav = ManagedPropertyRepository.Instance.GetProperties(current)
                    .OfType<IRefEntityProperty>()
                    .FirstOrDefault(p => p.Name == stepName)
                    ?? throw new InvalidOperationException(
                        $"RegisterRefProperty 路径 {current.Name}.{stepName} 不是已注册的引用导航（请先声明 RegisterRefId + RegisterRef）。");
                path.Add(nav);
                current = nav.RefEntityType;
            }

            string leafName = members[^1].Member.Name;
            var leaf = ManagedPropertyRepository.Instance.GetProperties(current)
                .FirstOrDefault(p => p.Name == leafName)
                ?? throw new InvalidOperationException(
                    $"RegisterRefProperty 末端 {current.Name}.{leafName} 不是已注册的托管属性。");

            if (leaf is INonDatabaseProperty)
                throw new InvalidOperationException(
                    $"RegisterRefProperty 末端须为落库列，{current.Name}.{leafName} 是不落库属性。");

            return (path, leaf);
        }

        private static string GetPropertyName<TProperty>(Expression<Func<TEntity, TProperty>> propertyExp)
        {
            if (propertyExp.Body is MemberExpression memberExp)
            {
                return memberExp.Member.Name;
            }
            if (propertyExp.Body is UnaryExpression unaryExp && unaryExp.Operand is MemberExpression operandMember)
            {
                return operandMember.Member.Name;
            }
            throw new ArgumentException($"传入的必须是一个纯粹的属性访问表达式。当前传入: {propertyExp}", nameof(propertyExp));
        }
    }
}
