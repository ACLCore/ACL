# 自定义页面与操作权限

模块定义按程序集组织。数据模型的页面属于 `ACLPlugins.Core.Foundation`（系统基础支撑），侧栏“数据模型”只是菜单分组。

## 一份声明

`IAppResourceProvider.GetResources()` 声明页面，`CustomActions` 声明按钮。无按钮的自定义页面也注册 `View`。实体页面使用 `PageViewConfig` 的命令元数据，两者同页时合并权限码。

权限唯一规则为 `CMD.{模块}.{页面资源编码}.{动作}`。模型数据使用 `ContentItems`，后端 `PermissionCodes.ContentItemSave` 的值为 `CMD.Core.Foundation.ContentItems.Save`。不提供旧码回退或单独覆盖页面动作权限码的机制。

扫描器和 `PageActionAccess` 共用动作及权限码解析。Provider 仍应为无依赖、无副作用的资源声明；扫描失败明确报错，本次不执行目录同步，避免把漏扫当成删除。

## Vue

扩展宿主统一下发 `actions`，普通自定义页面用 `$can('Action')`。直接挂载 Vue 的 Blazor 容器也通过 `PageActionAccess.GrantedKeysAsync` 获取动作，挂载身份包含动作集合以更新浏览器权限状态。

嵌入其他页面的模型数据组件使用自己的动作集合。没有显式传入 `grantedActions` 时通过 `/api/content/actions` 获取，禁止继承父页面的同名动作。此接口要求 `ContentItems.View`。

## Blazor

```razor
<PageActionView Module="Core.Foundation" Resource="@resource" Action="Save" GrantedActions="@actions">
    <button @onclick="Save">保存</button>
</PageActionView>
```

父页面通过 `PageActionAccess.GrantedKeysAsync` 一次获取 `actions` 并复用；不传 `GrantedActions` 时组件自行获取。动作组件仅控制展示，Command/API 或直接应用服务入口仍必须校验同一业务权限。数据范围和业务状态继续独立检查。

## 验证与运行

回归测试覆盖模型定义 11 项动作、模型数据规范权限码、无按钮页面、同页合并及 Provider 异常。扫描成功后，在模块定义中查询 Foundation，选中 `ContentTypes` 或 `ContentItems` 才查看其按钮。

Foundation 的 `startup.syncCatalog=false` 仍表示不在启动时自动同步；手动“扫描识别模块”不受此开关影响。部署新构建后需要执行扫描才能补齐目录。此次不改自动同步开关。开发阶段旧权限目录及角色授权应清理后按新定义重新生成，不提供旧码兼容。

## 模型定义页的动作入口

`Content/Definitions/ContentTypesPage.cs` 用 `page.CustomActions.AddCommand<THandler>()` 关联处理器。
动作键由 Handler 的 `[Command(PermissionCode = "CMD.模块.页面.动作")]` 最后一段提取，名称与图标也读取同一个特性。
`FoundationAppResources` 聚合该页面，模块加载器自动注册本代活动插件内带 `[Command]` 的具体 Handler，页面不参与注册。
后端调度直接检查 Handler 的 `PermissionCode`，页面关联不参与注册或鉴权。扫描器校验权限码所属模块、页面与声明一致。
新增动作时：实现并标注 Handler → 页面添加 `AddCommand<T>()` → 前端按动作键执行。无需逐条注册 Handler。

扩展宿主下发授权动作键 `actions` 与执行信息 `commands`。`createPageActions` 用相同动作键判断权限并选择 HTTP 或 Blazor 电路执行，业务事件集中在 `contentTypesActions.js`。
`ContentTypes.vue` 保留布局、状态及数据加载；列与载荷转换位于 `contentTypesFields.js`。

定位例子：搜索 `ConfigureField` → `ContentTypesPage` 的 `ConfigureContentFieldHandler` → 前端 `events.configureField`。
本地新增草稿、选择行、确认弹窗仍属于界面事件；执行业务命令时才调用 `page.execute`。没有关联命令的 `View` 不生成执行信息。

## 页面类型语义

`AppResource.PageType` 表示页面定义或入口类型，不表示最终渲染技术。
默认 `MetaPage`：由 `PageViewConfig` / 页面元数据生成，通常使用 `/view/{Code}` 路由。
`BlazorPage`：手写 Blazor 路由入口，可以在内部嵌入 Vue；`VuePage` / `ReactPage`：由扩展宿主加载的组件。
自定义入口显式声明类型。`EntityType` 只说明关联实体，扫描器不再用它猜测页面类型。

页面添加业务命令统一使用 `AddCommand<THandler>()`：元数据页为 `toolbar.AddCommand<THandler>()`，自定义页为 `page.CustomActions.AddCommand<THandler>()`。
自定义动作仍使用已有的 `List<PageAction>`，添加命令只是集合扩展方法，不引入新的集合或注册机制。模块加载自动登记带 `[Command]` 的 Handler，`AddCommandHandler<T>()` 仅供测试或特殊的显式登记场景。

命令自动发现只扫描当前活动模块自己的程序集，不扫描旧代、停用插件或宿主全部程序集。
抽象类型、开放泛型、没有 `[Command]` 的实现不会自动登记；处理器按 Scoped 生命周期创建，热重载时随新容器重新登记，权限检查保持不变。

模型定义列表与字段列表统一使用 `PageListView`，修改暂存后一次保存。保存命令按实际变更要求原有 Add/Edit/Delete（字段同理）权限，事务内复用各行处理器。公共组件规范见 [页面组件标准](page-component-standards.md)。
