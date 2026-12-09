# 0003：路径投影用标量子查询一次取齐

## 状态

已采纳（2026-10-29）

## 背景

列表常要显示别的表的字段，例如供应商列表显示物料名称和物料的单位。历史上用 `RegisterVirtual` 读导航 + 页面 `LoadsNavigation` / `OnFetched` / `Resolve*` 兜底，多套实现并存，导出与筛选不一致，多跳为空。

## 决定

不落库的标量只有两类：

1. **路径投影（跨表引用属性）** `RegisterRefProperty(e => e.UnitName, e => e.Material.Unit.Name)`：启动校验路径；每列生成一段标量子查询（多跳在子查询里 LEFT JOIN），筛选、排序、关键字和查出后装载（列表 / 导出 / 选中导出 / 子表 / 页面 FetchData 覆写，一条 `WHERE Id IN` 取齐）都用这一段；筛选与关键字走 `FilterParser`，用户给的值一律走参数。软删除与组织隔离进子查询条件，目标表有组织隔离而会话没有组织时直接拒绝；**不**套目标表行范围。关联不上则空。没经网关装载时（仓储读出、内存新建）沿导航取值，规则与导航相同：作用域外读旧实体抛内部错误，新实体给默认值；改了外键，已装载的值作废。
2. **本行计算** `RegisterComputed`：只依赖本实体字段的公式，不可排序筛选。跨表必须用 `RegisterRefProperty`。

实体取值统一 `GetProperty`；不再有 `GetView` / `GetVirtual` / `LoadsNavigation` / `NavigationPreloader` / 为投影写的 `Resolve*` 或 `OnFetched` 补丁。

Lookup 只在编辑时用；数据源经全局过滤排除软删除。停用即软删除。

## 考虑过但没选

- 自动 JOIN DisplayProperty：不采用（隐式 JOIN）。
- JOIN 套目标行范围：不采用。
- 保留按导航 IN 预加载：不采用（排序筛选导出仍要第二套）。
- 命名 View / 借用字段：不采用（与 UI 撞名，且非领域词）。用「路径投影」。

## 后果

- [0001](0001-lazy-nav-scope-and-closed-graph.md) 里「借字段跟导航表达式默认值」作废；路径投影优先由网关装载值，没装载时按导航规则读，不静默给空。
- 聚合类展示（如多组织名称顿号拼接）不是单路径，仍可由页面批量装配到普通不落库列。
