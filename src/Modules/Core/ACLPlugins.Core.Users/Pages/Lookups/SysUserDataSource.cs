using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.DataSources;
using SqlSugar;
namespace ACLPlugins.Core.Users.Services;

[DataSource("SysUser")]
public sealed class SysUserDataSource : DataSource<SysUserOption>
{
    public override string Title=>"选择用户";
    public override string ValueField=>nameof(SysUserOption.Id);
    public override string DisplayField=>nameof(SysUserOption.UserName);
    protected override bool IsSelectable(SysUserOption row)=>row.IsEnabled;
    protected override void BuildColumns(DataSourceColumns<SysUserOption> columns)
    {
        columns.Add(row=>row.UserCode).Header("用户编码").Width(140);
        columns.Add(row=>row.UserName).Header("用户名称");
        columns.Add(row=>row.AccountStatus).Header("账号状态").Width(120);
    }
    protected override async Task<ISugarQueryable<SysUserOption>> BuildQueryAsync(DataSourceContext context)
    {
        var query=(await context.QueryAsync<SysUser>()).Where(row=>!row.IsDeleted);
        if(context.HasKeyword(out var keyword))
            query=query.Where(row=>row.UserCode.Contains(keyword) || row.UserName.Contains(keyword));
        return query.Select(row=>new SysUserOption {
            Id=row.Id,UserCode=row.UserCode,UserName=row.UserName,IsEnabled=row.IsEnabled,
            AccountStatus=row.IsEnabled ? "启用" : "账号已停用"
        });
    }
}
