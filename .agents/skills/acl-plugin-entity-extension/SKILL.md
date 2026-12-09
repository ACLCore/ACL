---
name: acl-plugin-entity-extension
description: >-
  ACLPlugins 物料/单据怎么加字段：主数据列、业务模块自己的表、厂里自定义属性。
  写物料扩展、QMS/WMS 挂页签、IEntityPagePartContributor、
  ContributedParts、同主键 1:1 嵌入页时必须遵循。
  禁止两个实体映射同一张物料表，禁止把要计算、要筛选的字段放进自定义属性。
---

# 物料和单据怎么加字段

主数据保持薄。其它模块来挂页签，不要改物料表。

## 三种放法

| 放哪 | 谁维护 | 怎么存 | 例子 |
|---|---|---|---|
| 物料表上的列 | 物料模块 | 直接加列 | 编码、名称、来源、来料检验 |
| 业务模块自己的表 | 品质/仓库等插件 | 一张一对一或一对多的表，主键跟物料一样 | 检验周期（`QmsItemSetting`）；仓库库存与存储设置（WMS 已通过 `WmsMItemExtContributor` 贡献 `WmsMItemStock` / `WmsMItemStorage`） |
| 厂里自定义属性 | 实施配置 | 先定义属性，再给物料填值 | 客户别名、厂内俗称 |

判断：MES、品质、仓库都拿来做条件的 → 物料表。某个业务自己要算、要筛的 → 那个业务自己的表。只给人看、给人打的 → 自定义属性。

## 禁止

- 两个实体映射同一张物料表
- 业务插件给物料表加列
- 用一大段 JSON 当扩展模型
- 检验周期、上架策略、安全库存放进自定义属性
- 物料模块引用品质、仓库的类型
- 隐式把别的模块页面焊进物料页

## 平台两扇门

1. **页签**：插件登记 `IEntityPagePartContributor`。物料记录页 `AsTabs().Child(...).ContributedParts()`。
2. **保存后**：需要跟着走的事才登记 `IEntitySavedObserver`。不要在物料每次保存时给业务表插空行。物料是软删：运维把 `IsDeleted` 改回即可恢复，**不要**在删物料时清掉品质行、自定义属性值或供应商引用。

一对一的业务表 **主键 = 物料 Id**，类上标 `[HardDelete]`（这张表自己被删时物理删行，同一主键才能再插入）和 `[SameKeyAs("MItem")]`（第一次保存带着物料 Id 按修改提交，库里没有行时插入；不标会报「记录不存在」）。嵌入页绑 `BindField = "Id"`。打开页签只读：没有行就给一张带着物料 Id 的空白表单，**点保存才写入**。一对多没有行就是没填，不要补空行。

保存走 DataOperations：客户端已经带了非空 Id、库里又没有行时，按新增写入并保留这个 Id，不要 ResetId。

自定义属性编码不能撞物料列，也不能用检验周期、安全库存这类业务字段名。

```csharp
View.Layout(root => root
    .Row("Auto", x => x.Master())
    .Row("*", tabs => tabs.AsTabs()
        .Child(p => p.PropertyValueList)
        .ContributedParts()));
```

```csharp
yield return new EntityPagePartContribution
{
    HostEntityName = "MItem",
    Title = "质量设置",
    ViewCode = "QmsItemSetting",
    BindField = "Id",
    Order = 30
};
```

页签实体是 `QmsItemSetting`（表 `QMS_ITEM_SETTING`，主键等于物料 Id）。不合格单是 `QmsNcr`，不是物料扩展。

列表新增/修改写在本页 `OnDetails`；另开单据或审核壳用 `ContentView` + `CommandResult.Open`，见 `acl-plugin-viewcode-part`。

## 物料边界

`MItem` 没有库存数量、收发料、BOM、默认仓。保质期、批次、来料检开关留在物料。检验周期在品质自己的表（`QmsItemSetting`），库存与存储设置已由 WMS 通过 `WmsMItemExtContributor` 挂载 `WmsMItemStock` / `WmsMItemStorage`。
