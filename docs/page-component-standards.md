# 公共列表页面标准

元数据页和自定义业务列表统一使用 `PageListView`。`AclPageRenderer` 负责实体页面的元数据加载与装配，自定义页面负责特殊布局。

## 页面只提供这些内容

- `uiConfig`：沿用 `PageViewConfig` 的列、查询、命令、编辑方式元数据。列使用 `propertyName / label / editorType / isRequired`。
- `loadRows(request)`：返回 `{ items, total }`，total 为非负数表示服务端分页，为 -1 表示完整数据由表格分页。查询条件、排序、分页和上下文通过 request 传递。
- `saveChanges(changes)`：一次接收 `inserts / updates / deletes`。全部成功才 resolve，失败必须 reject；多行写入由业务后端保证事务，不能把逐行 HTTP 循环当成一次成功保存。
- `executeAction(command, context)`：执行特殊业务动作。标准新增、修改、删除和保存由公共列表处理。
- `createRow()`、`canEditRow(row)`：需要时提供新行初始值和编辑条件。

`PageListView` 统一拥有选择、草稿、修改标记、删除暂存、校验、防重复提交、工具栏和保存结果。失败保留编辑内容，不把失败当成空列表。不在业务页面重复实现这些行为。

实体页面的查询与提交位于 `entityListData.js`，不在公共编辑流程中硬编码业务接口。自定义页面用相同元数据和交互，业务 API 可以不同。

## 组件边界

普通业务列表不直接使用 `vxe-table` 或自行组合 `AclTable` 与 CRUD 工具栏；使用 `PageListView`。基础组件内部可以使用底层表格。标准工具栏统一由 `PageToolbar` 生成，不在业务页面手写新增/修改/删除/保存按钮。

主子表必须先选中主记录才显示子表内容。主记录为空时不渲染子表区域，主表占满可用高度；选中主记录后才创建子表。子表工具栏命令和导出命令仍按父键状态禁用，命令执行层继续校验父键，不能依赖前端按钮状态保证关联完整性。

标准主子表只展开一层。子表页面不再自动创建孙子表区域；需要更深层关系时使用独立页面或明确的业务入口，避免在同一页面连续堆叠表格。

自定义 `Layout` 也遵守同一条主记录门控：布局引擎在没有主记录时移除 `Child` / `ChildrenOf` 所在节点及其空容器、分隔条，主内容自动填满；页面定义不需要重复写显示条件。

不新增另一套列格式、动作格式、自动保存定时器或草稿组件。特殊内容通过已有布局组件组合，业务页面不复制公共编辑流程。导入、导出、详情等功能只有在页面实际实现并声明命令后才显示。

页面命令的名称、图标、权限和执行目标来自后端声明。标准本地编辑动作只改变草稿；后端提交必须按实际新增、修改、删除逐项鉴权。保存按钮不额外创造一条宽泛权限。

Host 的 `actions` 是保留的授权集合，由 `$can` 使用。嵌入组件的独立业务权限用明确的 `grantedActions` 参数传入，或者查询自己的权限接口，不能借用父页面权限。

模型定义页是自定义列表参考：`ContentTypes.vue`（布局）、`contentTypesFields.js`（列及载荷）、`contentTypesTable.js`（命令组合）、`contentTypesActions.js`（业务调用）。列表使用与实体页相同的保存流程。

## 实体能力的边界

`PageListView` 不依赖实体数据接口、`EntityCrud`、`EntityFormModal`、`AclImportModal` 或实体子表组件。
实体页由 `AclPageRenderer` 装配这些能力，实体查询、导出与筛选树数据访问集中在 `entityListData.js`。

可选能力必须显式提供：`openRecord`（详情/弹窗/标签页）、`exportRows`（导出）、`loadFilterRows`（筛选树数据）、`prepareNewRow`（例如实体编码生成）。声明相应功能却没有实现时明确报错，不切换其他执行路径。子表面板通过 `children` 插槽和 `hasChildPanel` 接入。


## 模型数据与草稿离开保护

`ContentItems.vue` 使用公共列表，`loadRows` 把公共分页、排序和 `columnFilters` 转换为内容 API 参数。动态字段表单通过 `openRecord` 接入；新增、修改在表单内保存，删除由列表暂存并一次提交。批量删除复用 `ContentItems.Delete`，内容管理器负责同一事务，接口不逐行提交。

列表和弹窗通过 `pendingChanges.js` 登记未保存状态。离开检查按将被替换的 DOM 子树执行：取消保留草稿，确认后丢弃草稿，保存期间禁止离开。确认和保存中提示统一调用 HostUI MessageBox，不使用浏览器 confirm/alert；异步确认期间防止重复弹窗，确认后再次检查保存状态。模型目录、主子表选择、宿主导航、标签关闭、标签菜单刷新以及切换组织/账号使用同一检查，确认后才执行重载或更改会话。F5、Ctrl+R（含 Shift）和 Cmd+R 在存在未保存修改或保存任务时先使用同一 HostUI 提示；确认丢弃后刷新，取消保留编辑。浏览器工具栏刷新或直接关闭标签页仍使用原生离开提示，网页不能替换其样式。

相关查询接口显式复用页面 View 权限，查询不得补写模型定义。基础字段在创建模型时生成。HTTP 回归测试验证匿名拒绝、业务权限复用、增改删独立授权、组织隔离以及批量删除回滚。


## 组织可见性

组织管理列表、选择弹窗、登录组织下拉和数据范围树统一使用 `OrganizationVisibility`，不在页面或 Lookup 中自行拼接 `GetManagedOrgCodesAsync` 过滤。它通过既有 `IOrgMembershipGuard` 取得当前用户及会话组织的管理范围，提供 `Nodes`、`LoginOrganizations`、`Scope(orgCode)`。缺少权限服务时遵循默认拒绝规则；完整组织树仅用于计算登录边界和 `CoversAll`，不得作为候选返回。

`OrganizationRowFilter` 已注册到框架的实体行范围入口，按 `SysOrg` 实体名覆盖各插件的共享实体副本，使列表、导出和数据源选择（DataSource）统一过滤。自定义 SQL 入口使用 `OrganizationVisibility.LoadAsync`，关键词和已选键只能在已过滤的结果上筛选。不要跨用户或会话缓存组织快照。组织管理范围与按业务操作计算的数据授权范围含义不同，后者继续使用 `IOrganizationDataScope`。

组织规则位于共享源码的 `OrganizationVisibility.cs`（当前用户可见性快照）和 `OrganizationScopeNodes.cs`（组织树边界计算）。用户组列表的成员统计与节点名称汇总放在 `UserGroupAppService.Queries.cs`，页面的 `OnFetchedAsync` 只负责装配只读展示属性。自定义单元格通过 `disabled` 接收元数据的只读结果，不重复维护成员或角色数量规则。


## 公共组织与数据范围选择

选择直接绑定到真实目标属性。标量和聚合集合都用 BindProperty(...).BindDataSource(...).AsLookup()；树形由来源元数据控制。完整子表仍使用 BindChildProperty；同一集合不能同时声明两种编辑入口。

```csharp
View.BindProperty(p => p.Scopes).Header("数据范围")
    .BindDataSource("Organization.Scope").AsLookup()
    .MatchBy(scope => scope.NodeCode)
    .DisplayFrom(group => group.ScopeNames)
    .Parameter("orgId", group => group.OrgId);
```

Parameter 的必填字段为空时禁止打开选择；上游改变时关闭旧会话，清空依赖目标及显示摘要。可选参数可以为空，但它变化时同样使旧选择失效。Readonly、校验和草稿仍作用于真实目标属性。

列表与表单共用 AclSelectionInput。已有集合必须通过已授权父记录的字段读取接口取得 complete=true 的完整快照；封闭图里的 [] 不能证明完整。无独立子页 View 权限仍可读取声明在已授权父页上的选择字段；父行和子行范围继续检查，部分集合不能冒充完整集合。

确认只产生一次字段编辑；取消不改草稿，不保存数据库。已有子项保留 ID、并发字段及附加数据。DisplayFrom 仅复用批量摘要减少逐行读取，不改变选择目标。页面保存复用 __editedChildren 和既有聚合事务。

命令通过 context.select({parameters,initialKeys,lockedKeys}) 取得结果或 null；数据源在命令元数据中声明一次。业务脚本不导入选择组件、不处理挂载和关闭回调。

全选仍逐条保存，空集合无数据权限；组织边界和可选节点由现有 OrganizationVisibility / OrganizationScopeNodes 控制。

### 保存边界与聚合提交原则

列表保存与详情保存统一走同一聚合提交入口：在最外层建立整份聚合的事务，按操作类型处理根记录，仅遍历已加载子项并由变更状态判断是否写入，保存成功后才清理脏标记。

本项目对应为 `SaveRecord<T>` → `DataSaveExecutor.CommitAsync<T>` → `DataSaveExecutor.ApplyAsync<T>`：只有一处事务和一套记录管道。HTTP 载荷的子集合由原始 JSON 明确表达；进程内 `BatchSaveDto` 取显式加载的聚合集合，二者进入同一核心。单条保存是一个记录的批次。公共保存代码不识别组织、数据范围、供应商或物料名称，也不按是否包含子表切换处理路径。


## `__editedChildren`

列表与弹窗通过 `__editedChildren` 声明本次明确编辑的聚合子集合名。单条、批量和嵌套子表同一契约：

- 只有列出的聚合集合才参与对账；未列出的导航保持原样，避免封闭图空数组误删。
- 列出并提交空数组表示明确清空。
- 声明是严格校验：字段必须存在、为可保存的聚合集合，并提交数组。未知字段、普通字段或只读导航被声明编辑时，整单拒绝，不能静默忽略后返回成功。
- 它只表达修改范围，不识别页面、实体或版本。

## 普通子表与附加子表

按「这条记录归谁管」选挂法，不按界面要不要显示选：

- **普通子表** `BindChildProperty(p => p.Details)`：父记录的一部分，进弹窗、随父保存。弹窗只用来快速新增/修改父记录时加 `.HideInDialog()`，仍随父保存。
- **附加子表** `AttachChild<TChild>("Members", nameof(TChild.RoleId))`：别的对象列在父记录下面，只出现在列表页下方页签，自己增删改，永不进弹窗、不随父提交。父实体上不需要列表属性；已有只读导航时写 `AttachChild(p => p.PageViews)`。Layout 用 `.Child("Members")` 按名字引用。
- `parentField` 多数是子表指向父行 Id 的外键。若存的是编码等非 Id，可写成过滤参数名（如组织页的 `OrgRowId`），子表页用 `UseFilterParameter` + `OnQuerying` 把行 Id 换成实际过滤值。
- 不要为了挂页签在父实体上加 `[Children(Aggregate = false)]` 列表。
- `EntityFormModal` 排除弹窗子表的条件是 `attached || hideInDialog`（实现：`childExcludedFromDialog`），不是只看 `HideInDialog`。

## 页面与按钮权限

请求路径上，页面能否打开、工具栏和自定义页按钮是否显示，逐项调用 `HasPermissionAsync`：

- 实体工具栏：`CommandToolbarVisibility.FilterForUserAsync`（内部按 `VisibilityCodes` 调 `HasPermissionAsync`）。
- 自定义页：`PageActionAccess.GrantedKeysAsync`（同样逐项 `HasPermissionAsync`）。

模块停用与会话有效性对管理员同样生效。不要用「是管理员」或 `GetGrantedPermissionsAsync()` 的结果（含 `*`）代替上述路径——集合里的 `*` 不区分模块是否停用。菜单等展示仍可读权限集合；`PermissionDecisionGuardTests` 守住 Razor / `ACLPlugins.Core.Security` 里对 `GetGrantedPermissionsAsync` 的调用次数（见测试基线）。

另有同步集合辅助：`PermissionCodes.IsActionVisible`、`CommandToolbarVisibility.IsVisible(cmd, granted)` 会认集合里的 `*`，供单测或已知权限集合的离线判断；页面请求路径不要改走它们。

## 多语言（PO 本地化）

- **C# 与 PageView**：`Header("...")`、`DomainName("...")`、`[Display(Name = "...")]`、`[Command(Label = "...")]` 保持写中文原文（即 PO `msgid`），框架在读取或元数据构建时按当前请求 `UICulture` 自动调用 `UiText.T`。
- **异常提示**：抛出 `AppException` 子类（`InvalidRequestException`、`DuplicateException`、`ConflictException`、`ForbiddenException`、`NotFoundException`）时，带变量的文案必须使用模板参数重载 `new InvalidRequestException("订单 {0} 不存在。", orderNo)`，禁止使用 `$"..."` 字符串插值。
- **Vue / JS**：Vue 模板与脚本中使用已注入的 `t('中文原文', arg0)`（纯 JS 中调用 `window.AclI18n.t(...)`）。
- **插件 PO 文件**：在插件项目下放置 `Localization/en-US.po`（无需修改 `.csproj` 或 `Startup`，构建与 Shell 加载会自动识别）。公共按钮与通用词条放在 `ACLPlugins.Host/Localization/en-US.po`，各插件自动继承并可覆盖本插件词条。


## 列单元格合并

在 `OnList` 中为需要合并的列声明 `.MergeCells()`，例如
`View.BindProperty(p => p.PageCode).Header("页面标识").Readonly().MergeCells();`。
不声明的列正常显示；`.MergeCells(false)` 可取消继承的标识。无需表格总开关，Readonly 不是启用条件。
多个标记列各自独立合并当前页连续相同的非空原始标量值，按排序、筛选后的实际显示顺序计算，不跨页、不合并空值。
只影响显示，不改记录、ID 或提交行为；可编辑列仍仅编辑实际操作的记录，不做整组更新。
公共 AclTable 统一实现；启用时关闭横纵虚拟滚动。简单版只支持平面列表，树表不应用合并；暂不提供跨列分组规则。
