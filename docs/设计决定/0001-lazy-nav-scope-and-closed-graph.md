# 0001：懒导航作用域与出线封闭图

## 状态

已采纳（2026-10-13）

## 背景

`#43` 去掉进程级 `EntityRuntime.LazyLoader`：已物化实体在无 ambient / owning loader 时访问懒导航抛内部错误，避免绕过行范围。

DataOperations 查询在方法内 `UseLazyLoader`，返回后 ASP.NET JSON 仍会读公共子列表属性（如 `Taxonomy.Terms`），触发 Zone B 懒加载异常。

## 决定

1. **Zone A（操作内）**：可懒加载。
2. **Zone B（出线）**：封闭图。DataOperations 出线前对整棵对象图做 **Seal**：未装载的 `IListProperty` → `LoadPropertyValue` 空集合；未装载的 `IRefEntityProperty` → `LoadPropertyValue` null。**已装载**的列表和引用递归其子实体（引用去重），封闭过程不得发起查询。例如 `Order.Details` 已 Eager、但 `Detail.Values` 未装载时，仍须把 `Values` 封成空，否则序列化明细仍会抛错。
3. **`BindChildProperty`** 只声明 UI 子表，不自动 Eager。
4. JSON 需要带子表时，页面显式 **`View.EagerLoad`**（含嵌套路径，如 CodeRule.Details）。

不采用：序列化期继续懒加载；为 BindChild 再造 DetailEager / IncludeInList 第二套契约。

## 后果

- 打开分类法等 Dialog 子表页不再因列表序列化 `Terms` 而炸；嵌套图（检验单 Details→Values）同样安全。
- Inline 需要行内子表的页面须继续（或补上）`EagerLoad`。
- 数据操作出线后访问未 Eager 的导航得到空集合或 null（已 Seal），不再抛错；**未**经数据操作 Seal、作用域外直接读物化实体仍抛错（#43 护栏）。

## 2026-10-17：引用导航边界补全

- 引用加载状态由 `HasLoadedProperty` 判断，查无记录的 null 也是已加载结果，不能重复查库。
- 外键改变时清除对应引用缓存；业务赋值与数据层装载遵守相同规则。
- Seal 不改变外键、不标脏，不覆盖已加载引用。
- 路径投影（`RegisterPath`，见 [0003](0003-path-projection-left-join.md)）的值只来自读管道 JOIN 装载，不依赖导航是否已加载，也不再跟导航表达式兜底。
- 未经过 Seal 的持久化实体在作用域外读取未加载引用，仍抛出异常。不得用实体 Resolve 方法或无关页面预加载绕过边界。

### 引用赋值与输入边界

引用赋值先同步外键和引用并记录脏字段，再执行回调、校验与通知；通知观察者始终读取完整的新状态，引用回调保留真实旧值。显式赋 null 表示解除关联，与导航是否加载无关。共享 JSON 输入通过外键表达关联，不绑定单体导航对象（包括 null）；子集合输入保持原有契约。无需在实体 setter 中判断 JSON 来源。
