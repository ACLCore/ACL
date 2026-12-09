namespace ACLPlugins.Commands;

/// <summary>
/// 权限取决于 payload 指向的数据（如附件跟着宿主单据走），无法用固定权限码表达的命令。
/// 调度器改为调用 <see cref="AuthorizeAsync"/>，不再按权限码校验；返回 null 表示允许，否则为拒绝原因。
/// </summary>
public interface ICommandAuthorization
{
    Task<string?> AuthorizeAsync(string payloadJson);
}
