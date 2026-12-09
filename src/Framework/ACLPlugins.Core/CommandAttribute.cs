namespace ACLPlugins.Commands;

/// <summary>
/// 命令元数据特性。
/// 用于在 ICommandHandler 实现类上直接声明 UI 样式与 JS 关联路径，实现全自动绑定。
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public class CommandAttribute : Attribute
{
    /// <summary>
    /// 命令标识名称（如 "ImportData"）。若未指定，系统将根据类名自动推导（去除 Command / Handler 后缀）。
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// 别名列表（例如 ["Import"]），允许通过多个不同名称分发执行该命令。
    /// </summary>
    public string[]? Aliases { get; set; }

    public string? Label { get; set; }
    public string? Description { get; set; }
    public string? Icon { get; set; }
    public string? Appearance { get; set; }
    public string? ScriptUrl { get; set; }

    /// <summary>
    /// 权限编码（如 CMD.SupplierManager.Supplier.SyncErp）。若未声明，系统将根据约定自动推导。
    /// </summary>
    public string? PermissionCode { get; set; }

    /// <summary>
    /// 是否允许匿名执行（跳过权限校验）。
    /// </summary>
    public bool AllowAnonymous { get; set; }

    /// <summary>
    /// 是否必须在 Blazor 页面会话（HostUI.dispatchCommand）上执行。禁止经 HTTP /api/command/execute 调用。
    /// </summary>
    public bool RequiresBlazorCircuit { get; set; }

    public CommandAttribute() { }

    public CommandAttribute(string scriptUrl)
    {
        ScriptUrl = scriptUrl;
    }
}
