using System.Linq.Expressions;
using ACLPlugins.Security;

namespace ACLPlugins.Data.Services
{
    public interface IFilterExpressionSelector
    {
        Expression Select(LambdaExpression condition, LambdaExpression always);
    }

    /// <summary>默认：按 <see cref="DataAuthContext.IsLoadAll"/> 选择。</summary>
    public sealed class LoadAllFilterExpressionSelector : IFilterExpressionSelector
    {
        public static readonly LoadAllFilterExpressionSelector Instance = new();

        public Expression Select(LambdaExpression condition, LambdaExpression always)
            => DataAuthContext.IsLoadAll ? always : condition;
    }
}
