using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Core.CodeRule;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.DataSources;

namespace ACLPlugins.Core.Foundation.CodeRule.Services;

public sealed class NumberSegmentOption
{
    public string Name {get;init;}="";
    public string AlgorithmClass {get;init;}="";
    public string DllName {get;init;}="";
    public CodeRuleSegmentKind SegmentKind {get;init;}
    public CodeRuleAlgorithmRole Role {get;init;}
    /// <summary>列表展示：校验段用 Role 的 Display，其余用 SegmentKind 的 Display。</summary>
    public string TypeName {get;init;}="";
    public List<CodeRuleParamSpec> ParamSpecs {get;init;}=[];
    /// <summary>公共段加工目录；选算法时一并回填到明细行，供参数弹窗使用。</summary>
    public List<CodeSegmentTransformInfo> AvailableTransforms {get;init;}=[];

    public static string ResolveTypeName(ICodeRuleAlgorithm algorithm) =>
        algorithm.Role == CodeRuleAlgorithmRole.Check
            ? algorithm.Role.GetDisplayName()
            : algorithm.SegmentKind.GetDisplayName();
}

[DataSource("NumberSegment")]
public sealed class NumberSegmentDataSource:FieldDataSource<NumberSegmentOption>
{
    public override string Title=>"选择编码段算法";
    public override string ValueField=>nameof(NumberSegmentOption.AlgorithmClass);
    public override string DisplayField=>nameof(NumberSegmentOption.Name);

    protected override void BuildColumns(DataSourceColumns<NumberSegmentOption> columns)
    {
        columns.Add(r=>r.Name).Header("算法名称").Width(160);
        columns.Add(r=>r.AlgorithmClass).Header("实现类名").Width(280);
        columns.Add(r=>r.TypeName).Header("段类型").Width(100);
        columns.Add(r=>r.DllName).Header("DLL 名称").Width(160);
    }

    protected override Task<DataSourceRows<NumberSegmentOption>> LoadRowsAsync(DataSourceContext context)
    {
        var algorithms=context.GetRequiredService<ICodeRuleAlgorithmCatalog>().GetAll().ToArray();
        var specs=CodeRuleParamSpecLookup.Index(algorithms);
        var availableTransforms=CodeSegmentTransforms.Describe(
            context.GetRequiredService<ICodeSegmentTransformCatalog>().GetAll());

        IEnumerable<ICodeRuleAlgorithm> selected=algorithms;
        if(context.Purpose==QueryPurpose.SelectedValues){
            var keys=context.SelectedKeys<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            selected=selected.Where(algorithm=>
                keys.Contains(algorithm.GetType().FullName ?? ""));
        }
        else if(context.HasKeyword(out var keyword))selected=selected.Where(algorithm=>algorithm.Name.Contains(keyword,StringComparison.OrdinalIgnoreCase)
            || (algorithm.GetType().FullName??"").Contains(keyword,StringComparison.OrdinalIgnoreCase)
            || (algorithm.GetType().Assembly.GetName().Name??"").Contains(keyword,StringComparison.OrdinalIgnoreCase)
            || NumberSegmentOption.ResolveTypeName(algorithm).Contains(keyword,StringComparison.OrdinalIgnoreCase));

        var rows=selected.OrderBy(algorithm=>algorithm.GetType().FullName,StringComparer.Ordinal).Select(algorithm=>new NumberSegmentOption{
            Name=algorithm.Name,
            AlgorithmClass=algorithm.GetType().FullName??algorithm.GetType().Name,
            DllName=algorithm.GetType().Assembly.GetName().Name??"",
            SegmentKind=algorithm.SegmentKind,
            Role=algorithm.Role,
            TypeName=NumberSegmentOption.ResolveTypeName(algorithm),
            ParamSpecs=CodeRuleParamSpecLookup.Resolve(specs,algorithm.GetType().FullName??algorithm.GetType().Name),
            AvailableTransforms=availableTransforms
        }).ToArray();

        return Task.FromResult(context.Purpose==QueryPurpose.SelectedValues?new DataSourceRows<NumberSegmentOption>(rows):
            new(rows.Skip((context.PageIndex-1)*context.PageSize).Take(context.PageSize).ToArray(),rows.Length));
    }
}
