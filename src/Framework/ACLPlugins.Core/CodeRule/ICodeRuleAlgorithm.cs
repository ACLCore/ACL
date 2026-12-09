using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ACLPlugins.Core.CodeRule
{
    /// <summary>算法用途：编码段或校验段。由实现自己声明，不要靠类名猜测。</summary>
    public enum CodeRuleAlgorithmRole
    {
        [Display(Name = "编码段")]
        Segment = 0,
        [Display(Name = "校验")]
        Check = 1
    }

    /// <summary>编码段形态（常量 / 日期 / 流水等）。校验段用 <see cref="CodeRuleAlgorithmRole.Check"/>，不要再平行造一套类型枚举。</summary>
    public enum CodeRuleSegmentKind
    {
        [Display(Name = "自定义")]
        Custom = 0,
        [Display(Name = "常量")]
        Constant = 1,
        [Display(Name = "日期")]
        Date = 2,
        [Display(Name = "流水")]
        Sequence = 3
    }

    /// <summary>
    /// 编码段算法接口，在 <c>ConfigureServices</c> 中注册为 Transient 即可参与算法库同步、规则配置与编码生成。
    /// 公共加工请使用 <see cref="ICodeSegmentTransform"/>，校验码段请继承 <see cref="CheckDigitAlgorithm"/>。
    /// </summary>
    public interface ICodeRuleAlgorithm
    {
        string Name { get; }
        string Description { get; }
        string Generate(CodeRuleAlgorithmContext context);

        /// <summary>本段可配置参数。界面按此渲染。</summary>
        IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => Array.Empty<CodeRuleParamSpec>();

        CodeRuleAlgorithmRole Role => CodeRuleAlgorithmRole.Segment;

        CodeRuleSegmentKind SegmentKind => CodeRuleSegmentKind.Custom;

        /// <summary>正式生成时是否需要第二轮（带齐 ResetKey 与 SequenceProvider）。</summary>
        bool RequiresCollectedResetKey => false;
    }
}
