namespace ACLPlugins.Commands;

/// <summary>
/// 权限随 payload 变化的命令（如通用 CRUD：CMD.{模块}.{实体}.Add/Save/Delete）。
/// </summary>
public interface ICommandPermissionSource
{
    IReadOnlyList<string> GetRequiredPermissions(string payloadJson);
}
