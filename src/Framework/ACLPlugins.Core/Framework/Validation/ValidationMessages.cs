using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using ACLPlugins.Abstractions.Localization;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 校验提示的唯一出口：保存校验、赋值校验、页面元数据、内容模型都从这里取文字。
    /// 模板与显示名都是中文词条，先各自翻译再填参数；{0} 是字段显示名，{1}、{2} 是限制值。
    /// 模板里没有 {0} 时整句就是词条。不要先 string.Format 或插值，再交给这里。
    /// </summary>
    public static class ValidationMessages
    {
        public const string Required = "{0}不能为空";
        public const string MaxLength = "{0}的长度不能超过 {1}";
        public const string MinLength = "{0}的长度不能少于 {1}";
        public const string LengthBetween = "{0}的长度必须在 {1} 到 {2} 之间";
        public const string Range = "{0}必须在 {1} 到 {2} 之间";
        public const string Min = "{0}不能小于 {1}";
        public const string Max = "{0}不能大于 {1}";
        public const string Format = "{0}的格式不符合要求";
        public const string Invalid = "{0}的值无效";
        public const string Duplicate = "{0}不能重复";
        public const string NotInOptions = "{0}的值 [{1}] 不在选项里";

        public static string Text(Assembly? owner, string template, string display, params object?[] limits)
        {
            var args = new object?[limits.Length + 1];
            args[0] = UiText.T(owner, display);
            limits.CopyTo(args, 1);
            return UiText.T(owner, template, args);
        }

        /// <summary>联合字段（如联合排重）：每个显示名单独翻译后用「/」连接。</summary>
        public static string Text(Assembly? owner, string template, IEnumerable<string> displays)
            => UiText.T(owner, template, string.Join("/", displays.Select(d => UiText.T(owner, d))));

        /// <summary>
        /// 特性写了 ErrorMessage 就用它；否则按特性类型取默认模板。
        /// 自定义特性只在 IsValid 里返回文字时，<paramref name="returned"/> 当整句词条翻译。
        /// </summary>
        public static string For(Assembly? owner, ValidationAttribute attribute, string display, string? returned = null)
        {
            if (!string.IsNullOrEmpty(attribute.ErrorMessage))
                return Text(owner, attribute.ErrorMessage, display);

            return attribute switch
            {
                RequiredAttribute => Text(owner, Required, display),
                MaxLengthAttribute a => Text(owner, MaxLength, display, a.Length),
                MinLengthAttribute a => Text(owner, MinLength, display, a.Length),
                StringLengthAttribute { MinimumLength: > 0 } a => Text(owner, LengthBetween, display, a.MinimumLength, a.MaximumLength),
                StringLengthAttribute a => Text(owner, MaxLength, display, a.MaximumLength),
                RangeAttribute a => Text(owner, Range, display, a.Minimum, a.Maximum),
                RegularExpressionAttribute => Text(owner, Format, display),
                _ when !string.IsNullOrEmpty(returned) => UiText.T(owner, returned),
                _ => Text(owner, Invalid, display)
            };
        }
    }
}
