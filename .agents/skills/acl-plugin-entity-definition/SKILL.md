---
name: acl-plugin-entity-definition
description: ACLPlugins 框架中定义纯净业务实体以及通过 MSBuild 软连接 (File Link) 跨项目引用的规范指南。partial 属性按类型自动推断托管列、子表与关联引用；跨表取列用 [Ref(nameof(Nav), nameof(Nav.Field))]，本行公式用 [Computed]。
---

# ACLPlugins 实体定义与软连接引用规范指南

在 ACLPlugins 架构中，领域实体（Domain Entity）是系统的核心模型。为了实现底层统一的数据验证、脏属性追踪、零 ORM 耦合以及按需精准共享，所有实体必须严格遵循本规范。

---

## 一、六类托管属性标准写法（Source Generator 极简类型推断）

在继承自 `BaseEntity` / `ManagedEntity` 的 `partial class` 实体中，`ACLPlugins.Generators` 会在编译期根据属性类型与特性自动生成静态 `XxxProperty = P<T>.Register...` 与 `GetProperty / SetProperty`：

| 属性种类 | 实体中的声明写法 | 编译期生成的底层注册 |
| :--- | :--- | :--- |
| **1. 本表普通列** | `public partial T Prop { get; set; }`（**免标 `[ManagedProperty]`**；仅设默认值时标 `[ManagedProperty(DefaultValue = ...)]`） | `Property<T>`（`P<T>.Register`），参与脏字段追踪与局部 `UPDATE` |
| **2. 外键列** | 父表外键标 `[ParentId]`；外部弱引用外键标 `[RefId]` | `RefIdProperty<T>`（`P<T>.RegisterRefId`） |
| **3. 引用实体** | 外键同名（`属性名 + Id`）时直接写 `public partial Order? Order { get; set; }` 或 `[Ref]`；外键不同名时标 `[Ref(nameof(FkId))]` | `RefEntityProperty<T>`（`P<T>.RegisterRef`），支持按外键懒加载与赋值双向同步 |
| **4. 跨表取列（路径投影）** | `[Ref(nameof(Order), nameof(Order.OrderNo))] public partial string OrderNo { get; }`（支持一跳或多跳） | `RefProperty<T>`（`P<T>.RegisterRefProperty`），读管道自动生成标量子查询，支持筛选、排序、导出 |
| **5. 1:N 从属子表** | 聚合：`public partial List<OrderDetail> Details { get; }`（**免标 `[Children]`**）。服务端真要读、且不随父保存的 1:N 导航（如 `SysModule.PageViews`）标 `[Children(Aggregate = false)]`。多对多中间表关系写在中间表上，父实体**不要**为挂页签加反向 `List<>`；页面用 `AttachChild`，见 `acl-plugin-db-relationships` / `acl-plugin-entity-module` | `ListProperty<List<T>>`（聚合 `RegisterChildren`；`Aggregate = false` 为 `RegisterNavigationList`），只写 `{ get; }` |
| **6. 本行计算列** | `[Computed] public string LowerSpecText => ...;`（直接写 C# 表达式属性，免写 `[NotMapped]`，不写 `partial`） | `ComputedProperty<T>`（`P<T>.RegisterComputed`），仅依赖本行字段 |

### 标准纯净实体代码模板

```csharp
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 父实体示例：订单主表
    /// </summary>
    [Table("ORD_ORDER")]
    public partial class Order : BaseEntity
    {
        // ================= 1. 本表物理列（免标 [ManagedProperty]） =================
        [Required]
        [MaxLength(50)]
        [Display(Name = "订单编号")]
        public partial string OrderNo { get; set; }

        [Display(Name = "批次数量")]
        public partial int BatchQty { get; set; }

        [ManagedProperty(DefaultValue = 0)]
        [Display(Name = "不良数量")]
        public partial int DefectQty { get; set; }

        // ================= 2. 1:N 聚合子表（List<T> 自动识别，只写 get） =================
        [Display(Name = "订单明细列表")]
        public partial List<OrderDetail> Details { get; }

        // ================= 3. 本行计算列 =================
        [Computed]
        [Display(Name = "摘要统计")]
        public string Summary => $"总数:{BatchQty}, 不良:{DefectQty}";
    }

    /// <summary>
    /// 子实体示例：订单明细表
    /// </summary>
    [Table("ORD_ORDER_DETAIL")]
    public partial class OrderDetail : BaseEntity
    {
        // ================= 1. 本表物理列 =================
        [Required]
        [MaxLength(100)]
        [Display(Name = "项目名称")]
        public partial string ItemName { get; set; }

        // ================= 2. 指向父表的外键与导航实体 =================
        [ParentId]
        [Display(Name = "主订单Id")]
        public partial long OrderId { get; set; }

        [Display(Name = "主订单对象")]
        public partial Order? Order { get; set; }

        // ================= 3. 跨表路径投影 =================
        [Ref(nameof(Order), nameof(Order.OrderNo))]
        [Display(Name = "主订单号")]
        public partial string OrderNo { get; }
    }
}
```

### 默认值规则
- 常量默认值（字符串、`bool`、整型、枚举、`const` 字段）：`[ManagedProperty(DefaultValue = ...)]`；`decimal` 写 `1.0`（生成器自动强转为 `decimal`）。
- 审计时间（`CreatedAt` / `UpdatedAt`）由仓储保存管道统一盖戳，不在 `BaseEntity` 构造函数中预写 `_fieldManager`，以保持新建空实体零字典条目分配（`< 200 bytes`）。个别业务实体确需运行时初始值时，可在该实体构造函数或 `[BusinessRules]` 的 `Insert` 阶段赋值。

### 排重只用 `[NotDuplicate]`
- 单列唯一：属性上加 `[NotDuplicate]`，不要写 `Group`。
- 联合唯一：多个属性写同一个 `Group`；`ErrorMessage` 写在其中一列即可。
- **不要**在 `PageView` 里再写重复校验规则。

```csharp
[NotDuplicate(ErrorMessage = "供应商编码不能重复")]
public partial string Code { get; set; }

[NotDuplicate(Group = "TypeName", ErrorMessage = "同一类型的供应商名称不能重复")]
public partial SupplierType? Type { get; set; }

[NotDuplicate(Group = "TypeName")]
public partial string Name { get; set; }
```

### 默认软删，要真删才标 `[HardDelete]`
`[Table]` 只管表名。`BaseEntity` 的 `DeleteAsync` 默认软删。主键跟主数据相同的一对一表、有唯一键的子明细、中间表才标 `[HardDelete]`。

```csharp
[Table("MAT_MITEM")]
public partial class MItem : BaseEntity { }

[Table("QMS_ITEM_SETTING")]
[HardDelete]
public partial class QmsItemSetting : BaseEntity { }
```

不合格单 `QmsNcr`（表 `QMS_NCR`）不标 `[HardDelete]`，不能删除，只能取消。

例外：内容值索引 `SYS_CONTENT_VALUE`（`ContentValueRecord`）不是业务实体，不继承 `BaseEntity`，没有审计列、ETag、`IsDeleted`。它是内容行的派生数据：内容管理器在保存内容行的同一事务里整行重写，删除内容行时同一事务物理删除。

组织列：`OrgId` / `EnterpriseId` 一律 NOT NULL，全局行写 `*`（`IHasOrg.Global`），不再用空串表示全局。谁能写什么由 `OrgScope` 统一决定：只有系统会话（`DataAuthContext.LoadAll`）能写 `*`，用户会话写别的组织直接拒绝。

### 保存校验写在实体上，不写在 PageView

同一个实体源文件可以被多个插件软链接，运行时 `EntityRegistry` 只留后加载的那份 Type。任何按泛型 `T` 匹配的东西（`PageView<T>`、`IEntityRowFilter<T>`、`EntitySaveMiddleware<T>`）都只对登记时那份 Type 生效，另一份进来时静默失效。所以 PageView 没有保存钩子；规则跟着实体源文件走，几份拷贝行为就一致。

保存时发生的事分两种，放的地方不同：
- **不变量**：这行能不能写、写之前怎么规范化。写在实体上（字段特性 + `[BusinessRules]`），违反就抛异常回滚。
- **反应**：写完之后的审计、缓存失效、踢会话。写在关心它的插件里，登记 `ISaveMiddleware`（要新旧值对比时）或 `IEntitySavedObserver`（只要写完通知），按 `context.EntityType.Name` 匹配、用 `DirtyValue.Get<T>(entity, "列名")` 取值，不要 `is SysUser`。实体不知道反应存在。

**字段规则：只看本行，写成特性标在属性上。**

标准的直接用 `[Required]`、`[MaxLength]`、`[Range]`、`[RegularExpression]`、`[NotDuplicate]`。要看别的字段才能判断，自己继承 `ValidationAttribute`，`validationContext.ObjectInstance` 就是整个实体：

```csharp
[MaxLength(200)]
[RequiredWhenTypeIsOther]
public partial string? EnglishName { get; set; }

[AttributeUsage(AttributeTargets.Property)]
private sealed class RequiredWhenTypeIsOtherAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext ctx)
    {
        if (ctx.ObjectInstance is Supplier s && s.Type == SupplierType.其他 && string.IsNullOrWhiteSpace(s.EnglishName))
            return new ValidationResult("当供应商类型为其他时，英文名称不能为空");
        return ValidationResult.Success;
    }
}
```

不用注册，框架扫属性时自动接住，错误带字段名，前端能定位到控件。特性里不查库、不用 DI。`ValidationResult` / `ValidationContext` 和框架里同名，写全名 `System.ComponentModel.DataAnnotations.ValidationResult`。

提示文字统一由 `ValidationMessages` 生成并按语言翻译：标准特性不写 `ErrorMessage`，默认文案已覆盖必填、长度、范围、格式、排重。要自定义时写中文模板（`{0}` 是字段显示名）或整句中文，原文加进插件 `en-US.po`；不要 `string.Format`、`$"..."` 拼好再交出去，拼好的句子查不到词条。

**业务规则：跨表、区分增删改、要 DI，写成静态规则类，实体类上标 `[BusinessRules]`。**

```csharp
[Table("CSM_SUPPLIER")]
[BusinessRules(typeof(SupplierRules))]
public partial class Supplier : BaseEntity { }

public static class SupplierRules
{
    public static async Task OnSavingAsync(Supplier entity, DataAction action, IServiceProvider sp)
    {
        if (action == DataAction.Delete)
        {
            var materials = sp.GetRequiredService<IRepository<SupplierMaterial>>();
            if (await materials.GetCountAsync(m => m.SupplierId == entity.Id) > 0)
                throw new InvalidOperationException($"供应商【{entity.Name}】已维护物料，禁止删除！");
        }
        if (action == DataAction.Copy)
            entity.Code = null!;
    }
}
```

- 入口签名固定：`public static Task OnSavingAsync(TEntity entity, DataAction action, IServiceProvider sp)`。参数类型、顺序、`static`、返回 `Task` 都要对上，找不到会在第一次保存时抛异常说明缺哪个签名。类里其他 `Check`、`Normalize` 方法随意。
- 可选 `public static Task OnAggregateSavedAsync(TEntity, DataAction, IServiceProvider)`：主表和子表都写完、事务提交前调用，做整单检查（如"新建用户至少一个组织、只能一个默认组织"）。批量保存、导入每行写完也调。
- 子行规则需要跳过"刚在本次整单里新建的主表"时用 `SaveScope.IsNew(sp, parentId)`，框架在主表插入后、子表写完前登记。
- 规则类写在实体同一个文件里。软链接实体的工程不用多列一行，也不会漏掉规则。超过一百行的可以单独成文件，但每个软链接该实体的 csproj 都要一起 `Compile Include`（见 `MItem.cs` + `MItemRules.cs`）。
- 抛异常就是拒绝写入，整个事务回滚。单条保存、批量、删除、导入、子表对账都会走到。
- 执行顺序：字段特性先全部通过，再进 `OnSavingAsync`，再是插件登记的 `ISaveMiddleware`，最后写库。业务规则里不用再检查非空、长度。
- 规则类可以引用本插件的服务（`using ACLPlugins.Material.Services;`），前提是这个实体只被这一个插件软链接。会被多个插件软链接的实体（权限、主数据），规则只能依赖框架和 `ACLPlugins.Abstractions` 里的契约（`IOrgMembershipGuard`、`IUserGroupMembership`、`ICurrentUserService`…），用 `sp.GetService` 取，取不到就抛"服务不可用"，不要静默放行。
- 修改时载荷可能只带变更列，新旧值比较用 `DirtyValue.Pick(entity, nameof(X.Col), entity.Col, stored.Col)`。
- 实体编在不引用 `ACLPlugins.Data` 的工程里（如 `Workflows.Abstractions`）时拿不到 `DataAction`，这种只能用字段特性。
- 行范围过滤同理：会被多个插件软链接的实体登记 `IEntityRowFilterByName`（按实体名匹配、按列名建表达式），只编一份的实体才用 `IEntityRowFilter<T>`。
- `PageView` 上没有 `ConfigureRules` / `OnSavingAsync` / `OnSavedAsync` / `OnAggregateSavedAsync`，编译期就写不进去。

---

## 二、实体跨项目引用规范（按文件单点精准软连接模式）

### 1. 绝对禁止粗暴通配符与模块 `Import projitems`
在多插件/多程序集架构中：
- 严禁在模块 `.csproj` 中使用 `<Import Project="...projitems" />`；
- **严禁在 `.csproj` 中使用 `*.cs` 或 `**\*.cs` 粗暴包含所有实体文件**。

粗暴通配符会导致模块打包进大量无关的实体源码，不仅破坏插件封装隔离性，还会造成 `CS0433` 类型名称冲突。

解决方案可挂 `ACL.SharedEntities.shproj`（导入 `ACL.SharedEntities.projitems`）便于在工程树中浏览编辑；**任何模块不得 Import 该 projitems**。新增实体时同步写入 `projitems`，模块侧仍写精准 `Compile Link`。

### 2. 按文件单点精准软连接（要哪个，就单点引入那个 `.cs` 文件）

每一个插件模块在 `.csproj` 中，必须且只能针对它**真正用到的每一个 C# 实体文件**，显式写出对应的软链接项。

#### (1) 实体文件的统一存放位置
所有的共享实体源码统一放在解决方案根目录下的 `ACL.SharedEntities` 文件夹中：
```text
src/
├── ACL.SharedEntities/
│   ├── CodeRule/
│   │   ├── CodeRule.cs
│   │   ├── CodeRuleDetail.cs
│   │   └── SequenceCounter.cs
│   ├── Supplier/
│   │   ├── Supplier.cs
│   │   ├── SupplierAddress.cs
│   │   └── SupplierMaterial.cs
│   └── ...
```

#### (2) 模块 `.csproj` 单文件软连接规范示例

* **示例 A：SupplierManager 模块精确单文件软连接**
```xml
<!-- 软连接：需要哪个实体，就精确写出哪个实体文件的 Compile Link -->
<ItemGroup>
  <Compile Include="..\..\ACL.SharedEntities\Supplier\Supplier.cs" Link="SharedEntities\Supplier\Supplier.cs" />
  <Compile Include="..\..\ACL.SharedEntities\Supplier\SupplierAddress.cs" Link="SharedEntities\Supplier\SupplierAddress.cs" />
  <Compile Include="..\..\ACL.SharedEntities\Supplier\SupplierMaterial.cs" Link="SharedEntities\Supplier\SupplierMaterial.cs" />
  <!-- 跨领域依赖的单个实体文件 -->
  <Compile Include="..\..\ACL.SharedEntities\Material\MItem.cs" Link="SharedEntities\Material\MItem.cs" />
</ItemGroup>
```

* **示例 B：Foundation 模块精确单文件软连接**
```xml
<ItemGroup>
  <Compile Include="..\..\..\ACL.SharedEntities\CodeRule\CodeRule.cs" Link="SharedEntities\CodeRule\CodeRule.cs" />
  <Compile Include="..\..\..\ACL.SharedEntities\CodeRule\CodeRuleDetail.cs" Link="SharedEntities\CodeRule\CodeRuleDetail.cs" />
  <Compile Include="..\..\..\ACL.SharedEntities\CodeRule\SequenceCounter.cs" Link="SharedEntities\CodeRule\SequenceCounter.cs" />
</ItemGroup>
```

> **核心原则总结**：
> 1. **零通配符**：不使用 `*.cs`，每一个编译文件在 `.csproj` 中都有据可查。
> 2. **极度精准**：插件用到了 N 个实体，就只软链接这 N 个 `.cs` 文件，DLL 输出最纯粹干净。
> 3. **实时响应**：修改 `ACL.SharedEntities` 中任意 `.cs` 源文件，各软链接该文件的模块编译均自动同步。

---

## 三、托管属性职责边界（为什么要托管属性）

托管属性**不是**给页面绑列用的。各层职责如下：

| 能力 | 谁负责 | 说明 |
|------|--------|------|
| 页面列 / 表单 / Label | `BindProperty` | 认 CLR 属性名，与托管属性注册无关 |
| 哪些**行**增删改 | 前端分桶 | `BatchSaveDto` 的 Inserts / Updates / Deletes |
| 哪些**列**被 UPDATE | 托管脏字段 | `GetDirtyProperties()` → `SqlSugarRepository.UpdateAsync` 只写脏列 |
| 主从 / 懒加载 / 级联 FK | `[ParentId]` / `[RefId]` / `List<T>` | 托管属性的主要价值，见 `acl-plugin-db-relationships` |
| 保存期校验 | 实体特性 + `[BusinessRules]` | 字段特性由 `EntityRuleFactory` 校验，跨表/增删改走 `[BusinessRules(typeof(XxxRules))]` |

反序列化与 ORM 装配要用不同的挂起开关，不可混用：

- **反序列化赋值**：`ManagedEntity.SuspendValidation()` —— 跳过属性校验，**保留**脏字段（UPDATE 依赖脏字段）
- **ORM 从库映射**：`ManagedEntity.SuspendTracking()` —— 不留脏、不校验

`IsDirty` / `BeginEdit` / `CancelEdit` 仅服务端内存场景使用；Web 路径的行级变更由前端分桶告知。

---

## 四、检查与自我校验清单

在创建或修改实体及引用时，请务必核对以下规则：

- [ ] 实体类是否声明为 `partial class` 且没有引入任何 ORM 命名空间？
- [ ] 是否使用了原生 `[Table("...")]` 指定表名？
- [ ] 每一个公开属性是否都使用 `partial` 属性（或 `[Computed]` 表达式属性）交由 Source Generator 生成六类托管属性元数据？
- [ ] 聚合主从：子表外键标 `[ParentId]`，父表只写 `public partial List<TChild> Details { get; }`（无 `set`、构造里不赋空列表）。服务端真要读、不随父保存的 1:N 才标 `[Children(Aggregate = false)]`。多对多不要在父实体挂反向 `List<>`，页签用 `AttachChild`（见 `acl-plugin-db-relationships` / `acl-plugin-entity-module`）？
- [ ] 跨表取列是否使用了 `[Ref(nameof(Nav), nameof(Nav.Field))]` 而非在 `[Computed]` 中直接跨表读导航对象？
- [ ] `.csproj` 中是否完全禁用了 `*.cs` 通配符，改为按文件单点精准软链接？
- [ ] 本行字段校验是否都是属性上的特性？跨表/增删改规则是否在 `[BusinessRules]` 指向的规则类里？审计、缓存失效这类反应是否在插件的 `ISaveMiddleware` / `IEntitySavedObserver` 里而不在规则里？
