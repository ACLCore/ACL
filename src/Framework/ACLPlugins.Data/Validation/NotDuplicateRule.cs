using ACLPlugins.Core.Framework.Validation;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ACLPlugins.Core.Framework;
using SqlSugar;

namespace ACLPlugins.Data.Validation
{
    /// <summary>
    /// 排重校验的运行时实现，由 <see cref="NotDuplicateAttribute"/> 生成，不要在 PageView.ConfigureRules 里手动注册。
    /// 单条保存走一次 EXISTS；导入预校验通过 <see cref="NotDuplicateLookup"/> 批量探测，避免逐行查库。
    /// </summary>
    public class NotDuplicateRule : IValidationRule
    {
        private static readonly MethodInfo IsKeyTakenOpen = typeof(ACLPlugins.Security.OrgScopeQueries).GetMethods()
            .Single(m => m.Name == nameof(ACLPlugins.Security.OrgScopeQueries.IsKeyTaken) && m.IsGenericMethod);

        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Type, MethodInfo> IsKeyTakenClosed = new();

        public IManagedProperty[] Properties { get; }

        /// <summary>特性上的原文模板，{0} 是各列显示名用「/」连接。</summary>
        public string MessageTemplate { get; set; } = ValidationMessages.Duplicate;

        /// <summary>与 <see cref="Properties"/> 一一对应的 [Display] 原文；不设则用属性名。</summary>
        public string[]? DisplayNames { get; set; }

        public NotDuplicateRule(params IManagedProperty[] properties)
        {
            if (properties == null || properties.Length == 0)
            {
                throw new ArgumentException("必须提供至少一个属性进行联合排重校验。");
            }
            Properties = properties;
        }

        private string ResolveErrorMessage(Type entityType)
            => ValidationMessages.Text(entityType.Assembly, MessageTemplate, DisplayNames ?? Properties.Select(p => p.Name));

        public void Validate(ManagedEntity entity, ValidationContext context)
        {
            if (entity == null) return;

            var entityType = entity.GetType();
            var values = new object?[Properties.Length];
            for (int i = 0; i < Properties.Length; i++)
            {
                var propInfo = entityType.GetProperty(Properties[i].Name);
                values[i] = propInfo?.GetValue(entity);
                if (NotDuplicateLookup.IsEmpty(values[i]))
                    return;
            }

            var idProperty = entityType.GetProperty("Id");
            var currentId = idProperty?.GetValue(entity);
            bool isDefaultId = currentId == null
                || (currentId is long l && l == 0)
                || (currentId is int intVal && intVal == 0)
                || (currentId is Guid g && g == Guid.Empty)
                || (currentId is string s && string.IsNullOrEmpty(s));

            // 批量预取只记值不记行，已有记录的值会撞上自己，所以只给新行用。
            if (isDefaultId && NotDuplicateLookup.TryResolve(entityType, Properties, values, out var exists))
            {
                if (exists)
                    context.AddBrokenRule(ReportPropertyName(), ResolveErrorMessage(entityType));
                return;
            }

            var rootDb = (EntityRuntime.CurrentLazyLoader as SqlSugarLazyLoader)?.Db
                ?? throw new InvalidOperationException(
                    $"NotDuplicate check for {entityType.Name} ran outside any data operation (no current scope database). Validate inside DataOperations/UnitOfWork.");
            var db = SqlSugarDbRouter.Resolve(rootDb, entityType);

            var sugarParams = new List<SugarParameter>();
            var whereClauses = new List<string>();

            for (int i = 0; i < Properties.Length; i++)
            {
                var paramName = "p" + i;
                whereClauses.Add($"{Dialects.SqlDialectFactory.Column(db, entityType, Properties[i].Name)} = @{paramName}");
                sugarParams.Add(NotDuplicateLookup.CreateParameter(paramName, values[i]));
            }

            if (!isDefaultId)
            {
                whereClauses.Add($"{Dialects.SqlDialectFactory.PrimaryKey(db, entityType)} != @Id");
                sugarParams.Add(NotDuplicateLookup.CreateParameter("Id", currentId));
            }

            var whereSql = string.Join(" AND ", whereClauses);

            var isKeyTaken = IsKeyTakenClosed.GetOrAdd(entityType, t => IsKeyTakenOpen.MakeGenericMethod(t));
            var taken = (bool)isKeyTaken.Invoke(null, new object[] { db, whereSql, sugarParams.ToArray(), EntityDeleteBehavior.UsesSoftDelete(entityType) })!;
            if (taken)
            {
                context.AddBrokenRule(ReportPropertyName(), ResolveErrorMessage(entityType));
            }
        }

        /// <summary>
        /// 联合排重时优先把错误挂到非 *Id 列（如 Code），避免标红落在表单未展示的外键上。
        /// </summary>
        private string ReportPropertyName()
        {
            for (var i = Properties.Length - 1; i >= 0; i--)
            {
                var name = Properties[i].Name;
                if (!name.EndsWith("Id", StringComparison.Ordinal))
                    return name;
            }
            return Properties[0].Name;
        }
    }
}
