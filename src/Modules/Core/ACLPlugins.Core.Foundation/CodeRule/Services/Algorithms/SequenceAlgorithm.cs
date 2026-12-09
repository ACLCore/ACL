using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Core.CodeRule;
using System;
using System.Collections.Generic;

namespace ACLPlugins.Core.Foundation.CodeRule.Services.Algorithms
{
    public class SequenceAlgorithm : ICodeRuleAlgorithm
    {
        public string Name => "序列号生成算法";
        public string Description => "生成递增流水号，支持按天/月/年重置。参数: {\"Length\":4, \"ResetPolicy\":\"Daily\"}";
        public CodeRuleSegmentKind SegmentKind => CodeRuleSegmentKind.Sequence;
        public bool RequiresCollectedResetKey => true;

        public IReadOnlyList<CodeRuleParamSpec> GetParameterSpecs() => new[]
        {
            new CodeRuleParamSpec
            {
                Key = "ResetPolicy",
                RowField = "paramValue",
                Label = "重置周期",
                Editor = "select",
                DefaultValue = "Daily",
                IsRequired = true,
                Options = new List<EnumOption>
                {
                    new() { Key = "Daily", RawValue = "Daily", Label = "按天重置" },
                    new() { Key = "Monthly", RawValue = "Monthly", Label = "按月重置" },
                    new() { Key = "Yearly", RawValue = "Yearly", Label = "按年重置" },
                    new() { Key = "Never", RawValue = "Never", Label = "不重置" }
                }
            },
            new CodeRuleParamSpec
            {
                Key = "StartValue",
                RowField = "startValue",
                Label = "起始值",
                Editor = "number",
                DefaultValue = "1",
                Min = 0,
                Max = 99999
            },
            new CodeRuleParamSpec
            {
                Key = "Step",
                RowField = "step",
                Label = "步长",
                Editor = "number",
                DefaultValue = "1",
                Min = 1,
                Max = 100
            },
            new CodeRuleParamSpec
            {
                Key = "Length",
                RowField = "length",
                Label = "长度",
                Editor = "number",
                DefaultValue = "4",
                Min = 1,
                Max = 30,
                InValueColumn = false
            }
        };

        public string Generate(CodeRuleAlgorithmContext context)
        {
            var opts = context.ParsedOptions as SequenceOptions
                ?? SequenceOptions.Parse(context.Parameters);

            string resetKey = ResolveResetKey(opts, context);
            if (context.SequenceProvider == null)
                return FormatCounter(opts, 1);

            int counter = context.SequenceProvider.GetNext(context.RuleCode, resetKey);
            return FormatCounter(opts, counter);
        }

        /// <summary>把桶内 counter（从 1 起）格式化成流水段文本。</summary>
        public static string FormatCounter(SequenceOptions opts, int counter)
        {
            int actualValue = opts.StartValue + (counter - 1) * opts.Step;
            return actualValue.ToString().PadLeft(opts.Length, '0');
        }

        public static string ResolveResetKey(SequenceOptions opts, CodeRuleAlgorithmContext context)
        {
            if (!string.IsNullOrEmpty(context.ResetKey))
                return context.ResetKey;

            DateTime targetDate = context.BusinessDate ?? DateTime.Now;
            return opts.ResetPolicy switch
            {
                "Daily" => targetDate.ToString("yyyyMMdd"),
                "Monthly" => targetDate.ToString("yyyyMM"),
                "Yearly" => targetDate.ToString("yyyy"),
                "Never" => SequenceResetKey.Never,
                _ => targetDate.ToString("yyyyMMdd")
            };
        }
    }
}
