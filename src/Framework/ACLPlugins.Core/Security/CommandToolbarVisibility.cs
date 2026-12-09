using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Security
{
    /// <summary>
    /// 按当前用户裁剪实体页工具栏。保存按钮有新增/修改/删除任一即显示。
    /// 逐项使用统一权限检查，模块停用和会话有效性检查对管理员同样生效。
    /// </summary>
    public static class CommandToolbarVisibility
    {
        public static async Task<EntityViewMeta> FilterForUserAsync(EntityViewMeta meta, ICurrentUserService? user)
        {
            if (meta.Commands == null || meta.Commands.Count == 0)
            {
                return meta;
            }

            if (user == null)
            {
                return meta.CloneWithCommands(meta.Commands.Where(c => c.AllowAnonymous).ToList());
            }

            var visible = new List<EntityCommandMeta>();
            foreach (var cmd in meta.Commands)
            {
                if (await IsVisibleAsync(cmd, user))
                    visible.Add(cmd);
            }
            return meta.CloneWithCommands(visible);
        }

        public static bool IsVisible(EntityCommandMeta cmd, ISet<string> granted)
        {
            if (cmd.AllowAnonymous) return true;
            if (string.IsNullOrWhiteSpace(cmd.PermissionCode)) return false;
            return PermissionCodes.IsActionVisible(cmd.PermissionCode, granted);
        }

        private static async Task<bool> IsVisibleAsync(EntityCommandMeta cmd, ICurrentUserService user)
        {
            if (cmd.AllowAnonymous) return true;
            foreach (var code in PermissionCodes.VisibilityCodes(cmd.PermissionCode))
            {
                if (await user.HasPermissionAsync(code)) return true;
            }
            return false;
        }
    }
}
