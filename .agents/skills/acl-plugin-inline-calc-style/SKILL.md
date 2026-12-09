---
name: acl-plugin-inline-calc-style
description: |
  ACLPlugins 列表行内计算与条件样式规范。覆盖 BindComputed、WithClientScript/onCellChange、
  AddRowStyleRule、StyleWhen、保存时服务端重算。当实现行内自动计算、标液/读数/价差等联动、
  改格子算结果、不合格红字、合格整行变色、单元格/行条件样式时必须遵循。
---

# 列表行内计算与条件样式

行内编辑要「改 A 立刻出 B」时，按复杂度选型，**不要**为每个格子开 HTTP 计算接口。

## 选型（先判断）

| 需求 | 做法 | 位置 |
| :--- | :--- | :--- |
| 简单算术写回实体字段 | `BindComputed(p => 目标, p => 表达式)` + `BindProperty` 展示 | `OnGlobal` + `OnList` |
| 分支公式 / 多字段判定 / 跨行 | `WithClientScript` → `export function onCellChange` | `OnGlobal` + `wwwroot/scripts/` |
| **整行**颜色（背景/字体） | `AddRowStyleRule` | `OnGlobal` |
| **单元格**颜色（仅某列） | `BindProperty(...).StyleWhen(...)` | `OnList` / `OnDetails` |
| 落库权威结果 | `[BusinessRules]` 规则类里调领域 Service 再算一遍 | 实体文件 |

颜色必须用 CSS Token（`var(--acl-color-*)`），见 `acl-css-token-conventions`。

## 推荐组合模板

```csharp
protected override void OnGlobal()
{
    // 1) 简单写回
    View.BindComputed(p => p.ConsumeVolume, p => p.TestData2 - p.TestData);

    // 2) 复杂判定（可选）
    View.WithClientScript("/_content/ACLPlugins.YourModule/scripts/YourRowCalc.js");

    // 3) 整行样式：按行上已算出的字段判断
    View.AddRowStyleRule(
        p => !p.IsOutOfRange && p.FinalResult != null,
        inlineStyle: "color: var(--acl-color-success-text); background-color: var(--acl-color-success-bg)");
}

protected override void OnList()
{
    View.BindProperty(p => p.TestData).Header("初读数");
    View.BindProperty(p => p.TestData2).Header("终读数");
    View.BindProperty(p => p.ConsumeVolume).Header("标液消耗量").Readonly();

    // 4) 单元格样式：只染这一列
    View.BindProperty(p => p.FinalResult).Header("最终结果").Readonly()
        .StyleWhen(p => p.IsOutOfRange,
            inlineStyle: "color: var(--acl-color-danger-text); font-weight: 600");
}
```

```csharp
// 5) 服务端与前端同规则重算，以服务端为准落库。写在实体文件里，不写在 PageView。
[BusinessRules(typeof(TEntityRules))]
public class TEntity : BaseEntity { }

public static class TEntityRules
{
    public static Task OnSavingAsync(TEntity entity, DataAction action, IServiceProvider sp)
    {
        sp.GetService<YourCalcService>()?.Calculate(entity);
        return Task.CompletedTask;
    }
}
```

参考实现：`ACL.SharedEntities/ChemicalLab/SpotCheckWorkPlansDetail.cs` 末尾的 `SpotCheckWorkPlansDetailRules`。

## BindComputed

**优先胖箭头绑实体属性**（有列可展示）：

```csharp
View.BindComputed(p => p.ConsumeVolume, p => p.TestData2 - p.TestData);
View.BindProperty(p => p.ConsumeVolume).Header("标液消耗量").Readonly();
```

字符串名重载仅用于实体上**没有**对应属性的虚拟字段；虚拟字段不会自动出列，几乎总要再 `BindProperty` 到真实字段，业务代码优先胖箭头。

约束：

- 表达式仅支持字段、常量、`+ - * /`（见 `RuleValueExpressionParser`）
- 依赖字段为空时前端算术得 `NaN`，**不会覆盖**目标字段
- 必须与 `BindProperty` 同名目标字段配合，否则用户看不见结果

## WithClientScript / onCellChange

框架钩子通用；**业务脚本按模块自备**。

1. `OnGlobal`：`View.WithClientScript("/_content/{程序集名}/scripts/Xxx.js")`
2. 文件放插件 `wwwroot/scripts/`，构建拷到 `plugins/.../wwwroot`
3. 模块必须：

```js
export function onCellChange({ row, field, rows }) {
  // 只改 row 上的业务字段；不要操作 DOM
}
```

`PageListView` 顺序：行内编辑时 `applyComputedFields` → `onCellChange` → 标 dirty。列表加载只跑 `BindComputed`，**不**跑 `onCellChange`。

约定：

- 字段读写 / 数值 / 精度用现成 `window.AclUiRules`：`pick`、`setField`、`toNumber`、`round`（**不要**在业务脚本再抄一套）
- `BindComputed` 写回字段已走 `setField` + 默认最多 4 位；**最终结果**等业务字段按行上 `Precision`（缺省 2）`round` 后再比上下限
- 样式**不要**在 JS 里改 DOM；写好 `IsOutOfRange` 等字段，交给 `AddRowStyleRule` / `StyleWhen`
- 行内即时算 + **保存时 Service 再算**，两边规则一致

## 样式：行 vs 单元格

| API | 作用范围 | 列表是否生效 |
| :--- | :--- | :--- |
| `AddRowStyleRule` | 整行 | 是（`AclTable` `rowStyle` → vxe `row-style`；**行底色会合并进各单元格 `cell-style`**） |
| `StyleWhen` on `BindProperty` | 该列单元格 | 是（`cellStyleResolver` → `cell-style`） |

规则按顺序**首条命中**即返回（行样式）。不合格单元格红 / 合格整行绿时：

- 不合格：`StyleWhen(p => p.IsOutOfRange, ...)` 挂在具体列
- 合格：`AddRowStyleRule(p => !p.IsOutOfRange && ..., ...)` 整行
- 条件尽量用 **bool / 数值字段**（如 `IsOutOfRange`），少用枚举名与数字混比（前端 `1` vs `"Fail"` 易比不过）
- 行样式条件若含 `FinalResult != null`，未算出结果前**不会**整行变色（属预期）

`OnList` 与 `OnDetails` 的 `StyleWhen` 建议同步，避免弹窗与列表表现不一致。

### 样式「有规则但看不见」时

先查浏览器，再改业务配置：

1. `/api/meta/{ViewCode}/ui` 是否已有 `rowStyleRules` / 列上 `dynamicRules`（`behavior: Style`）
2. 行数据是否已有判定字段（如 `IsOutOfRange`、`FinalResult`）——算字段靠 `BindComputed` / `onCellChange`
3. DevTools：`td` 上是否有内联 `color` / `background-color`，而 `.vxe-cell` 仍是默认色 → **Host CSS 盖掉了**，不是 PageView 没配

框架约定（改 CSS / `AclTable` 时遵守，业务 PageView **不要**再叠一层 `!important` 抢颜色）：

- 文字色写在 `td`/`tr`，`.vxe-cell` 必须 `color: inherit`，**禁止**在 `.vxe-cell` 上 `color: … !important`
- 斑马纹不要用 `!important` 盖掉行条件底色
- `border--full` 会在 column 上画 `background-image`；`AclTable` 已把行底色落到单元格并清 `background-image`，业务侧继续只用 `AddRowStyleRule` / `StyleWhen` 即可

详见 `acl-css-token-conventions` 中「表格条件样式与 !important」。

## 禁止与避坑

1. **禁止**行内每个 keystroke 调后端计算 API（延迟差、易抖）。
2. **禁止**硬编码 `#ff0000` 等色值；用 `--acl-color-danger-text` / `--acl-color-success-bg` 等。
3. **禁止**只做前端算、保存不重算（绕过 UI 写库会脏数据）。
4. `BindComputed` 字符串虚拟列没有单独展示通道，不要当成「自动出一列」。
5. 跨行公式、加药量等复杂逻辑：行内脚本可先算展示，完整逻辑放 Service；未实现的公式不要假装已完备。
6. 注释不要写外部旧系统名或「对齐/一致」类表述。
7. **禁止**为「让红字/绿行显出来」在业务脚本里改 DOM，或在 `app.css` 给 `.vxe-cell` 再加颜色 `!important`。
8. Meta/计算都对但仍无色：先核对 Host `app.css` 与是否加载了最新 `AclTable.vue`（静态资源缓存），不要先改业务条件表达式碰运气。

## Checklist

- [ ] 简单算术 → `BindComputed` 胖箭头 + `BindProperty.Readonly`
- [ ] 复杂逻辑 → `WithClientScript` + `onCellChange`，只写 row 字段
- [ ] 整行样式 → `AddRowStyleRule`；单元格 → `StyleWhen`
- [ ] 颜色走 Token
- [ ] 实体 `[BusinessRules]` 里服务端重算
- [ ] `OnList` / `OnDetails` 样式规则一致（如需要）
- [ ] 若样式不可见：先查 meta + 行字段 + `.vxe-cell` 是否被 `!important` 盖住
