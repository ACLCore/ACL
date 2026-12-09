using System;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 自定义逻辑校验规则（万能钩子）
    /// </summary>
    public class HandlerRule : IValidationRule
    {
        public Action<ManagedEntity, ValidationContext> Handler { get; }

        public HandlerRule(Action<ManagedEntity, ValidationContext> handler)
        {
            Handler = handler ?? throw new ArgumentNullException(nameof(handler));
        }

        public void Validate(ManagedEntity entity, ValidationContext context)
        {
            Handler(entity, context);
        }
    }
}
