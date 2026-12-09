using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Core.CodeRule;
using System;
using System.Collections.Generic;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms
{
    public class TimeAlgorithm : ICodeRuleAlgorithm
    {
        public string Name => "时间编码算法";
        public string Description => "按格式输出当前日期时间。参数: {\"Format\":\"yyyyMMdd\"}";
        public CodeRuleSegmentKind SegmentKind => CodeRuleSegmentKind.Date;

        public IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => new[]
        {
            new CodeRuleParamSpec
            {
                Key = "Format",
                RowField = "paramValue",
                Label = "日期格式",
                Editor = "select",
                DefaultValue = "yyyyMMdd",
                IsRequired = true,
                Options = new List<EnumOption>
                {
                    new() { Key = "yyyyMMdd", RawValue = "yyyyMMdd", Label = "年月日（20260912）" },
                    new() { Key = "yyyyMM", RawValue = "yyyyMM", Label = "年月（202609）" },
                    new() { Key = "yyyy", RawValue = "yyyy", Label = "年（2026）" },
                    new() { Key = "yyMMdd", RawValue = "yyMMdd", Label = "短年月日（260912）" },
                    new() { Key = "yyyy-MM-dd", RawValue = "yyyy-MM-dd", Label = "带分隔日期（2026-09-12）" },
                    new() { Key = "yyyyMMddHHmmss", RawValue = "yyyyMMddHHmmss", Label = "日期时间（20260912153000）" },
                    new() { Key = "HHmmss", RawValue = "HHmmss", Label = "时分秒（153000）" }
                }
            }
        };

        public string Generate(CodeRuleAlgorithmContext context)
        {
            string format = (context.ParsedOptions as TimeOptions)?.Format
                ?? context.ParsedOptions as string
                ?? TimeOptions.Parse(context.Parameters).Format;
            DateTime targetTime = context.BusinessDate ?? DateTime.Now;
            return targetTime.ToString(format);
        }
    }
}
