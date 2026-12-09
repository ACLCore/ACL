namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 校验规则统一接口
    /// </summary>
    public interface IValidationRule
    {
        /// <summary>
        /// 对指定实体执行校验
        /// </summary>
        /// <param name="entity">待校验的实体</param>
        /// <param name="context">校验上下文</param>
        void Validate(ManagedEntity entity, ValidationContext context);
    }
}
