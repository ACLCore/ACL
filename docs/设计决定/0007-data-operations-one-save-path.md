# 0007：数据操作只有一条保存路径

## 状态

提议（2026-11-10）。详细设计见 [数据操作详细设计](../superpowers/specs/2026-11-10-data-operations-design.md)。

## 背景

`DataGateway` 一个文件 1515 行，承担查询、保存、导入、导出。拆文件本身收益有限，真正的问题是同一件事有多份实现：

1. **“保存一行”有四份**：主表保存、导入写入、子表对账、`EntityGraphSaver`。各份的步骤不同：导入和子表不执行 `OnFilling`；子表在插件中间件之后才校验；`EntityGraphSaver` 不经过范围卡口和插件中间件、每个节点都触发聚合钩子，手册却写着它“与 DataGateway 共用同一套保存规则管道”。
2. **“新增还是修改”有四份判断**，“动作对应的权限码”有两份映射，“按主键读原行（含软删）”有两份。
3. **单次调用的条件存在作用域实例上**（`_resolveViewCode`、`_skipEager`、`_deniedChildEntities`），钩子或规则里再查一次就会清掉外层条件，无权子表可能不再置空。
4. 实例既有 `new` 出来的，也有从容器取的。

## 决定

- 入口改名为**数据操作（`DataOperations`）**，目录 `Operations/`，命名空间 `ACLPlugins.Data.Operations`；端点改名为 `DataEndpoint`，`/api/data` 不变。获取有两种方式、结果必须相同：插件服务从 Shell 容器注入；框架端点、实体命令、附件访问用 `new DataOperations(ServiceProvider)` 建在请求的合并容器上（Shell 优先、Host 兜底）。端点不能改成只从 Shell 容器取——Host 上的行过滤器会丢。
- **保存一行只有一份实现**：`DataSaveExecutor.ApplyAsync` 保存一条聚合根，根和每个子行都走同一组步骤，顺序以现在的主表为准：查原行 → 范围 → `OnFilling` → 校验 → 管道（范围卡口 → 实体规则 → 插件中间件 → 仓储 → 保存后观察者）→ 子表。主表、导入、聚合保存都调用它，子表行由它递归处理。`ApplyAsync` 不开事务。
- **聚合钩子 `OnAggregateSaved` 只在根上触发**，在整张子表写完之后。这是 `[BusinessRules]` 和 `SaveScope` 注释里写明的语义；`SysRoleOrg` 的钩子按角色现有的全部范围校验，在子行上逐行触发会读到对账中途的数据。
- 原行由 `DataSaveExecutor.FindAnyByIdAsync` 按主键读（含软删）；子表对账已读出的原行直接传入，不再查一次。范围卡口只检查已预置的 `context.Original`，自己不再查库。
- **事务由最外层决定**：保存和批量保存一次提交一个事务；导入分块事务、失败逐行重试；聚合保存加入外层工作单元。
- `ChildListReconciler` 只决定子行的动作，不再自己建管道和校验。子表同步分两种：页面保存、批量保存、导入提交的是全量，没提交的子行删除（`Replace`）；聚合保存只增改、不删（`Upsert`），与现在 `EntityGraphSaver` 一致，因为服务端代码手里的聚合常常只放了新行。
- 删除 `IEntityGraphSaver` / `EntityGraphSaver`，改用 `DataOperations.SaveAsync<T>(aggregate)`；唯一调用方 ChemicalLab 同步迁移。
- **带主键修改、库里没有这条记录时报“记录不存在”**，不再静默新增。只有同主键 1:1 表（主键等于宿主记录的主键）首次保存需要按修改提交、按新增写入，这类实体标 `[SameKeyAs("宿主实体名")]` 显式声明，且宿主记录必须存在并对当前用户可见，现有 `QmsItemSetting`、`WmsMItemStock`、`WmsMItemStorage` 三张。这样按 `Save` 权限授权的请求不会建出普通实体的新记录。
- 导入块失败后逐行重试时，按 Excel 原始行重新解析出实体，不复用写过一次的实体；回滚撤不掉规则和中间件对内存实体的改动。
- 动作只由 `DataSaveExecutor.ResolveAction` 判断，权限码只由 `EntityPermission.ForSave` 映射，端点、命令、批量鉴权都用它们。
- 一次查询的条件都在 `DataQuery` 上，沿调用链传递；实例上不保存单次调用的状态。
- 内部拆出查询、保存、导入、导出四个执行器，都是 `internal sealed`，不配接口、不注册到容器。
- 直接调用仓储或 SqlSugar 的写方法，只有仓储自带的保证（客户端主键、审计字段、新行的组织范围），不执行页面规则、实体规则和插件中间件。禁止新增这种写法的架构棘轮测试推迟（见详细设计第 14 节），与本次重构无关。

## 考虑过但没选

- **只拆文件、保留各份实现**：文件变小，但四份保存逻辑继续各自演变，规则不一致的问题还在。
- **把规则下沉到仓储**：所有写入都会执行规则，但仓储没有页面元数据（`OnFilling`、页面校验），而且系统写入也会被迫执行业务规则。
- **给执行器配接口、注册到容器**：每个执行器只有一个实现、一个使用者，接口只增加跳转。
- **保留 `EntityGraphSaver` 并补上管道**：仍是第二份“保存聚合”的公共接口。

## 后果

- 子表和导入的行开始执行 `OnFilling`，子表校验提前到插件中间件之前。
- 聚合保存开始受数据范围约束、执行插件中间件；聚合钩子只在根上触发。ChemicalLab 的单据和明细都没实现聚合钩子，后一项对它没有实际影响。
- 未标 `[SameKeyAs]` 的实体，用不存在的主键按修改提交会被拒绝。新增同主键 1:1 表时必须标这个特性，否则首次保存报“记录不存在”。
- 导入模板、预校验、导入接受 `viewCode`，按当前页面解析列和匹配规则；不传时仍按默认页面。
- 保存后观察者（`IEntitySavedObserver`）由保存管道自带，不再靠 Host 容器登记 `EntitySavedObserverMiddleware`：插件服务注入 `DataOperations` 保存和页面保存一样会调用观察者。
- 保存动作只在一处判断（`ResolveAction`），端点、命令的鉴权和执行都用它：`action=Update` 但主键为空的行按新增鉴权。
- 类、命名空间、端点改名：`DataGateway` → `DataOperations`，`ACLPlugins.Data.Gateway(.Pipeline)` → `ACLPlugins.Data.Operations(.Pipeline)`，`DataGatewayEndpoint` → `DataEndpoint`。插件实现 `ISaveMiddleware`、`IEntitySavedObserver` 要改 `using`。路由 `/api/data` 不变。
- `IEntityGraphSaver` 是公开接口，删除对插件是破坏性变更；仓库内只有 ChemicalLab 一个调用方，随本次迁移。
- 文档随改名一起更新：手册 `data.md`、`overview.md`、`entity.md`、`guide/skills.md`；技能 `acl-plugin-db-crud`、`acl-plugin-db-relationships`、`acl-plugin-framework` 里 `DataGateway` 和 `IEntityGraphSaver` 的写法；`acl-plugin-entity-extension` 增加 `[SameKeyAs]`。术语表增加“数据操作”，“数据网关”标为旧称。
