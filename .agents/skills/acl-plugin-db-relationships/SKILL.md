---
name: acl-plugin-db-relationships
description: ACLPlugins 框架中实体之间主从关系（1:1、N:1、1:N）的声明规范与懒加载机制指南。当需要在实体中声明外键、子列表、单体引用或跨表路径投影列时，必须遵循此规范。
---

# ACLPlugins 实体关系声明与懒加载指南

在 ACLPlugins 框架中，所有实体间的关联操作（主外键关联、一对一、一对多、跨表路径投影）均由 `ManagedEntity` 元数据引擎与 `ACLPlugins.Generators` 编译期生成器驱动。业务层不需要显式写 `.Includes()` 等 ORM 级联操作，只需声明 `partial` 属性即可自动完成。

## 一、N:1 或 1:1（单体引用与路径投影）的声明

当实体（如 `OrderDetail`）需要引用另一个实体（如 `MItem`）时，成对声明**外键属性**和**导航实体属性**：

### 1. 声明外键与引用实体

```csharp
[Table("ORD_ORDER_DETAIL")]
public partial class OrderDetail : BaseEntity
{
    // 1. 外键列：外部弱引用标 [RefId]（父表外键标 [ParentId]）
    [RefId]
    [Display(Name = "物料")]
    public partial long? MaterialId { get; set; }

    // 2. 引用实体：外键名为「属性名 + Id」（MaterialId）时自动配对，免标 [Ref]；
    //    若外键不同名，显式写 [Ref(nameof(OtherFkId))]
    public partial MItem? Material { get; set; }

    // 3. 跨表路径投影列（支持一跳或多跳）：读管道按标量子查询自动装载，支持筛选、排序、搜索、导出
    [Ref(nameof(Material), nameof(MItem.Name))]
    [Display(Name = "物料名称")]
    public partial string MaterialName { get; }
}
```

### 2. 路径投影铁律
- 列表要显示关联实体上的列时，统一用 `[Ref(nameof(Nav), nameof(Nav.Field))]` 声明只读 `partial` 属性 `{ get; }`。
- **禁止**在 `PageView.OnFetchedAsync` 中手写 `ids.Contains` 查表回填单值关联列。
- 若要在关联字段基础上二次计算，先用 `[Ref(nameof(Nav), nameof(Nav.Field))]` 投出原始字段，再用 `[Computed]` 写本行公式；**禁止**在 `[Computed]` 中直接跨表读取导航对象（如 `Material?.Name`）。对照 `SysUserOrgRole.RoleName`。
- 列映射自动跳过路径投影（只读且实现 `INonDatabaseProperty`），导航属性不建列（属性类型是实体）。`View.EagerLoad` 只用于要写进主表 JSON 的子列表。

## 二、1:N（一对多子列表）的声明

当主表（如 `Order`）需要包含多个明细行（如 `OrderDetail`）时：

### 1. 在子表 (Child) 中声明指向父表的外键 `[ParentId]`

```csharp
[Table("ORD_ORDER_DETAIL")]
public partial class OrderDetail : BaseEntity
{
    [ParentId, Required]
    public partial long OrderId { get; set; }
}
```

### 2. 在父表 (Parent) 中声明只读 `List<T>` 子列表

在 `partial class` 父实体中，直接声明 `public partial List<TChild> ... { get; }`（生成器自动识别 `List<TChild>` 为聚合子表并生成 `RegisterChildren` + `GetLazyList`）：

```csharp
[Table("ORD_ORDER")]
public partial class Order : BaseEntity
{
    // 聚合子表：自动按子表 [ParentId] 外键懒加载，保存父实体时按提交内容对账增删改
    // 注意：集合只写 { get; }，禁止声明 set，禁止在构造函数中赋空列表
    [Display(Name = "订单明细列表")]
    public partial List<OrderDetail> Details { get; }

    // 子表按 [ParentId] 指向本实体、服务端真要读且不随父保存时（如 SysModule.PageViews）：
    // [Children(Aggregate = false)]
    // public partial List<SysPageView> PageViews { get; }
    // 保存父实体时不对账；页面挂页签用 AttachChild(p => p.PageViews)。
}
```

多对多中间表（用户-角色、组织-用户）的关系只写在中间表上：`[ParentId]` / `[RefId]` 外键加 `[Ref]` 显示列。另一侧实体**不加**反向 `List<>`（不要为了页签写 `[Children(Aggregate = false)]`）；页面要列出时用 `AttachChild<中间表>("Members", nameof(中间表.RoleId))`。关联键不是父行 Id 时（如按组织编码），`parentField` 可写成过滤参数名，由子表页解析，见 `acl-plugin-entity-module`。

## 三、业务层使用与避坑 (CRITICAL)

### 懒加载分区（Zone A / Zone B）

| 区 | 何时 | 规则 |
|----|------|------|
| **Zone A（操作内）** | `UseLazyLoader` / UoW / 仓储已挂 loader | 可访问 `parent.Children` 触发懒加载；行范围跟当前操作 |
| **Zone B（出线后）** | 离开 DataOperations、进入 JSON/HTTP | 封闭图：出线前**递归** Seal——未装载子列表写成空集合，已装载子行再封其下级；网关返回后读未 Eager 的导航得空集合。未经网关的物化实体在作用域外读导航仍抛错（#43） |

- **`BindChildProperty`**：声明随父保存的聚合子表 UI（可 `.HideInDialog()`），**不会**自动 Eager。
- **`AttachChild`**：声明列表页附加关系页签（不进弹窗、不随父提交）；父实体可不挂 `List<>`。弹窗侧 `EntityFormModal` 用 `childExcludedFromDialog` 同时排除 `attached` 与 `hideInDialog`。
- **JSON 里要带子表**（如 Inline 行内编辑 `CodeRule.Details`）：页面显式 `View.EagerLoad(p => p.Details)`。
- Dialog + 子表按父键另 API 拉取：不必 Eager；列表里子表为空即可。

1. **操作内少写 ORM Include**：Zone A 里访问导航即可懒加载。Web 出线要带的子表用 `View.EagerLoad`，不要指望序列化去撞 getter。
2. **反向联动修改**：在代码里给引用实体赋值（例如 `detail.Material = newItem`），底层会自动提取 `newItem.Id` 更新到 `detail.MaterialId`，并触发属性脏标记，开发者无需手动写 `detail.MaterialId = newItem.Id`。
3. **级联保存外键回填**：`DataOperations.SaveAsync(parent)` 会根据子实体上的 `[ParentId]`（`ReferenceType.Parent`）外键声明，自动把父表生成的 Id 写回子表，开发者不必预先填 `SupplierId` 一类字段。

## 四、底层生成的注册机制（可观测收益）

页面绑定走 `BindProperty`，与托管属性注册无关。编译期生成的静态注册带来的是：

- `[ParentId]`（`RegisterRefId(..., ReferenceType.Parent)`）+ 网关保存（页面或 `DataOperations.SaveAsync`）→ 子表外键自动回填
- `partial List<T> { get; }`（`RegisterChildren` + `GetLazyList`）→ 首次访问子列表时按外键查一次并缓存
- 引用实体 `partial TEntity?`（`RegisterRef` + `GetRefEntity` / `SetRefEntity`）→ 单体引用懒加载与外键双向同步
- `[Ref(nameof(Nav), nameof(Nav.Field))]`（`RegisterRefProperty`）→ 列表查询自动拼接标量子查询，支持跨表列筛选、排序与导出
