---
name: acl-menu-code-conventions
description: >-
  ACLPlugins 侧栏菜单 Code 与常量命名规范（SuperRoot / Root / Folder / Module）。
  当新增或修改 IMenuRegistrar、MenuRegistration、CustomMenuCatalog 常量、
  SYS_MENU 默认侧栏项、ParentCode、AutoRegisterMenus 相关代码时必须遵循。
---

# ACLPlugins 侧栏菜单 Code 命名规范

侧栏菜单的 **常量名** 与 **Code 字符串值** 使用同一套四层语义，禁止魔法字符串散落。

权威常量集中在 `CustomMenuCatalog`（`src/Framework/ACLPlugins.Core/Plugins/CustomMenuCatalog.cs`）。
模块通过 `IMenuRegistrar` + `MenuRegistration` 登记默认项。

---

## 一、四层模型

```text
SuperRoot          ← 隐式总根（侧栏不展示）
  └─ Root          ← 一级分区（左侧图标条）
       └─ Folder    ← 二级及以下目录（无 Path）
            └─ Module  ← 具体页面（有 Path）
```

| 层级 | 含义 | 常量名后缀 | Code 值形态 |
|------|------|------------|-------------|
| SuperRoot | 应用总根，唯一 | `SuperRootCode` | `sys.app-root` |
| Root | 一级分区 | `*RootCode` | `sys.{section}` |
| Folder | 目录节点 | `*FolderCode` | `sys.{section}.{folder}` |
| Module | 页面叶子 | `*ModuleCode` | `sys.{section}.{folder?}.{page}` |

---

## 二、常量名（C#）

### 必须

1. 所有稳定侧栏 Code 定义为 `CustomMenuCatalog` 的 `public const string`。
2. `MenuRegistration.Code` / `ParentCode` **只引用这些常量**，禁止字面量 `"sys.xxx"`（测试可用常量）。
3. 按节点类型选后缀：
   - 总根：`SuperRootCode`（不要叫 `SystemRootCode`）
   - 一级：`SystemRootCode`、`MasterDataRootCode`…
   - 目录：`SecurityFolderCode`、`SystemSettingsFolderCode`
   - 页面：`UsersModuleCode`、`RolesModuleCode`、`MenuBuilderModuleCode`…

### ParentCode 选型

| 当前节点 | ParentCode 常量应是 |
|----------|---------------------|
| 一级 Root / 挂在总根下的 Module | `SuperRootCode`（或空，合并时视为总根） |
| Folder / Module 挂在某 Root 下 | `*RootCode` |
| Module / 子 Folder 挂在某 Folder 下 | `*FolderCode` |

**示例（系统 → 权限 → 角色）：**

```csharp
Code = CustomMenuCatalog.RolesModuleCode,
ParentCode = CustomMenuCatalog.SecurityFolderCode, // 父是 Folder
```

```csharp
Code = CustomMenuCatalog.SecurityFolderCode,
ParentCode = CustomMenuCatalog.SystemRootCode,      // 父是 Root
```

---

## 三、Code 值（字符串）

### 必须

1. 使用小写点分段：`sys.{segment}.{segment}…`
2. **值与树路径一致**：子节点 Code = 父 Code + `.` + 本段语义名
3. 段名用英文短词：`system`、`masterdata`、`security`、`settings`、`users`、`roles`、`menus`、`general`、`pageconfig`、`plugins`
4. 段内不用连字符：用 `masterdata`，不用 `master-data`
5. SuperRoot 固定：`sys.app-root`

### 从 Code 读层级

| Code 形态 | 层级 | 判断 |
|-----------|------|------|
| `sys.app-root` | SuperRoot | 固定唯一 |
| `sys.{section}` | Root 或一级 Module | 有 `Path` 为 Module，无 `Path` 为 Root |
| `sys.{section}.{folder}` | Folder | 无 `Path` |
| `sys.{section}.{folder}.{page}` | Module | 有 `Path` |

示例：`sys.system.security.users` → `sys` 命名空间 → `system` Root → `security` Folder → `users` Module。

### 推荐对照

| 常量 | Code 值 |
|------|---------|
| `SuperRootCode` | `sys.app-root` |
| `SystemRootCode` | `sys.system` |
| `MasterDataRootCode` | `sys.masterdata` |
| `ReportsRootCode` | `sys.reports` |
| `LogsRootCode` | `sys.logs` |
| `SecurityFolderCode` | `sys.system.security` |
| `SystemSettingsFolderCode` | `sys.system.settings` |
| `UsersModuleCode` | `sys.system.security.users` |
| `RolesModuleCode` | `sys.system.security.roles` |
| `MenuBuilderModuleCode` | `sys.system.settings.menus` |
| `GeneralSettingsModuleCode` | `sys.system.settings.general` |
| `PluginsFolderCode` | `sys.system.plugins` |
| `PluginListModuleCode` | `sys.system.plugins.list` |
| `ModuleDefinitionModuleCode` | `sys.system.plugins.modules` |
| `PluginLogModuleCode` | `sys.system.plugins.log` |
| `DashboardModuleCode` | `sys.dashboard`（一级页面，可直接挂 SuperRoot） |

业务插件挂共享 Root 示例：`ParentCode = CustomMenuCatalog.MasterDataRootCode` → 子节点 `Code = sys.masterdata.supplier`。

### 禁止

- 段内连字符：`sys.master-data`（应使用 `sys.masterdata`）
- 扁平无层级：`sys.users`、`sys.security`
- 与权限码混用：侧栏 Code ≠ `CMD.Core.Users.SysUser.View`
- 与插件资源 Code 强行相同：拖拽模块可用 `Core.Users.SysUser`，侧栏用 `UsersModuleCode`

---

## 四、登记与自动合并

1. 模块实现 `IMenuRegistrar.GetMenus()`，返回 `MenuRegistration`；用 `AddMenuRegistrar<T>()` 注册。
2. 总开关 / 插件 config / 子开关均名 `AutoRegisterMenus`；最终 = Host 总开关 AND 插件 `menu.autoRegisterMenus` AND 条目开关。
3. 插件 `config.json` 示例：

```json
"menu": {
  "autoRegisterMenus": true
}
```

（有 `IMenuRegistrar` 的模块应显式写出；缺省仍为 true。）
4. 合并策略：**按 Code 插入缺失项；已有节点会同步更新 `Path`，但保留用户修改过的 Title 与父级**。
5. 改 Code 值必须同步：常量、`ProtectedCodes`、平台 Root 定义（`EnsurePlatformRoots`）。

---

## 五、新增菜单检查清单

- [ ] 在 `CustomMenuCatalog` 增加对应 `*RootCode` / `*FolderCode` / `*ModuleCode`
- [ ] Code 值 = 父 Code + `.` + 本段（SuperRoot / 一级 Module 例外）
- [ ] `ParentCode` 后缀与父节点类型一致（Root / Folder / SuperRoot）
- [ ] 受保护页面加入 `ProtectedCodes`
- [ ] 在所属模块的 `*MenuRegistrar` 中登记，勿写回集中骨架业务页

---

## 六、反例

```csharp
// ❌ 魔法字符串 + 扁平 Code
Code = "sys.users",
ParentCode = "sys.security",

// ✅
Code = CustomMenuCatalog.UsersModuleCode,
ParentCode = CustomMenuCatalog.SecurityFolderCode,
```

```csharp
// ❌ 把应用总根叫成 SystemRoot
public const string SystemRootCode = "sys.app-root";

// ✅
public const string SuperRootCode = "sys.app-root";
public const string SystemRootCode = "sys.system";
```
