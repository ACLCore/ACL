---
title: 权限与菜单
description: 菜单四层、CMD./API./AI. 权限前缀与组织数据范围。
outline: [2, 3]
---

# 权限与菜单

侧栏导航、页面按钮、接口访问，都由后端统一声明，再按当前用户、当前会话组织、已授角色过滤。没有查看权限的菜单项不会下发到前端。能打开页面只说明有查看权限，不等于有写入权限。

## 菜单四层模型

系统菜单是固定的四层树。标准节点编码集中在 `CustomMenuCatalog`：

```text
SuperRoot     应用总根（sys.app-root，侧栏不直接渲染该层）
  └── Root    一级业务分区（如：系统、基础数据、报表、日志）
        └── Folder  功能目录（仅作分组，无路由）
              └── Module  叶子功能页（绑定具体 Path 与查看权限码）
```

| 层级 | 编码示例 | 典型节点 |
|---|---|---|
| `SuperRoot` | `sys.app-root` | ACL系统 |
| `Root` | `sys.system`、`sys.masterdata` | 系统、基础数据 |
| `Folder` | `sys.system.security` | 访问控制、系统设置 |
| `Module` | `CustomMenuCatalog.RolesModuleCode` | 角色管理、图书 |

插件实现 `IMenuRegistrar`，在 `ModuleStartup.ConfigureServices` 里调 `AddMenuRegistrar<T>` 登记菜单。插件 `config.json` 里 `menu.autoRegisterMenus` 为 `true`（默认）时，宿主启动阶段会把菜单项幂等合并进 `SYS_MENU`。

## 权限编码体系

框架按访问入口把权限码分成三类前缀，都经 `PermissionCodes` 构造：

| 前缀 | 构造方法 | 适用对象 | 示例 |
|---|---|---|---|
| `CMD.` | `PermissionCodes.ForAction(module, resource, action)` | 页面查看与工具栏动作（`View`、`Add`、`Save`、`Delete`、`Export`、`Import`） | `CMD.Library.Book.View` |
| `API.` | `PermissionCodes.ForApi(module, resource, action)` | 插件自定义 `ApiEndpoint` 独立接口 | `API.Library.Book.Query` |
| `AI.` | `PermissionCodes.ForAi(module, resource, action)` | 暴露给业务助手的 `[AiTool]` 工具方法 | `AI.Library.Book.Query` |

### 保存时的二次鉴权

工具栏按钮是否启用，只是前端交互提示。保存请求到达数据操作时，会解析本批实际发生的动作（新增行 → `Add`、修改行 → `Save`、删除行 → `Delete`），逐项核对当前用户是否持有对应 `CMD.` 权限。任一动作未授权，整批保存都被拒。

## 组织与角色范围模型（`SYS_ROLE_ORG` 与 `SYS_USER_ORG`）

组织成员资格与角色适用范围严格分离（详见设计决定 `0002`）：

1. **角色适用组织范围（`SYS_ROLE_ORG`）**：
   - 普通角色可绑一个或多个有效登录组织；全局角色用唯一的 `OrgId = "*"` 表示（管理员角色必须是全局角色；全局范围不能与具体组织混用）。
   - 用户组（`SysUserGroup`）只能授明确包含该组所属组织的普通角色，不能授全局角色。
2. **用户组织成员关系（`SYS_USER_ORG`）与角色关联（`SYS_USER_ORG_ROLE`）**：
   - 用户可加入多个组织。登录会话里的 `OrgId` 是当前活动组织。
   - 还没有任何登录组织的用户可以分配角色或加入用户组，并因此得到角色适用组织或用户组所属组织。已经属于其他组织但不属于目标组织的用户仍被拒绝。退出角色或用户组不删除已经补上的组织。全局角色不造出登录组织。
   - 角色只在「用户属于当前活动组织」且「角色适用范围包含当前活动组织（或为全局 `*`）」时生效。在侧栏底部切换组织后，系统立刻按新组织重新解析生效角色与权限。
3. **组织可见性服务（`OrganizationVisibility`）**：
   - 组织管理列表、登录组织下拉、数据范围树，统一用 `OrganizationVisibility`（基于 `IOrgMembershipGuard`）。不要在业务页或 Lookup 里手写拼接组织编码过滤。写自定义原生查询时，先调 `OrganizationVisibility.LoadAsync` 拿到已过滤的可见组织范围，再在结果上叠关键字条件。
