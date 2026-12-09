using ACLPlugins.Data;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Security;

/// <summary>
/// 实体操作权限码：<c>CMD.{Module}.{Entity}.{Action}</c>。
/// 与 DataOperations / 发号 API 共用；模块优先取 PageView 所在插件程序集。
/// </summary>
public static class EntityPermission
{
    public const string Add = "Add";
    public const string Save = "Save";
    public const string Delete = "Delete";

    public static string For(string entity, string action)
        => PermissionCodes.ForAction(ResolveModule(entity), entity, action);

    /// <summary>保存动作对应的权限动作名：新增、复制要 Add，删除要 Delete，修改要 Save。</summary>
    public static string ActionName(DataAction action) => action switch
    {
        DataAction.Insert or DataAction.Copy => Add,
        DataAction.Delete => Delete,
        _ => Save,
    };

    public static string ForSave(string entity, DataAction action) => For(entity, ActionName(action));

    public static string ResolveModule(string entity)
    {
        var pageType = PageViewLocator.FindConfigType(entity);
        var fromPage = PermissionCodes.ModuleFromAssembly(pageType?.Assembly);
        if (!string.IsNullOrEmpty(fromPage)) return fromPage;

        var entityType = EntityRegistry.GetEntityType(entity);
        var fromEntity = PermissionCodes.ModuleFromAssembly(entityType?.Assembly);
        if (!string.IsNullOrEmpty(fromEntity)
            && !fromEntity.Equals("ACL.SharedEntities", StringComparison.OrdinalIgnoreCase)
            && !fromEntity.StartsWith("ACL.Shared", StringComparison.OrdinalIgnoreCase))
        {
            return fromEntity;
        }

        return PermissionCodes.ModuleRuntime;
    }
}
