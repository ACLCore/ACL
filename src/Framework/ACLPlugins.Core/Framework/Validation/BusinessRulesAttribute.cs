using System;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 指向实体的业务规则类。该类须有
    /// <c>public static Task OnSavingAsync(TEntity entity, DataAction action, IServiceProvider sp)</c>；
    /// 可选 <c>OnAggregateSavedAsync</c>（同签名），主表与子表都写完、事务提交前调用。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public sealed class BusinessRulesAttribute : Attribute
    {
        public BusinessRulesAttribute(Type rulesType)
        {
            RulesType = rulesType ?? throw new ArgumentNullException(nameof(rulesType));
        }

        public Type RulesType { get; }
    }
}
