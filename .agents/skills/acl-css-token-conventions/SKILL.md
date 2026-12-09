---
name: acl-css-token-conventions
description: Use when writing or modifying any CSS, inline styles, or UI component styles in the ACLPlugins project. Use when adding colors, fonts, spacing, border-radius, or any visual value to CSS or HTML. Use when asked to style buttons, alerts, toolbars, or any UI element. Use when writing fluent-* markup, setting command Appearance, or loading Web Components polyfills.
---

# ACLPlugins CSS & Design Token 规范

## 核心原则

**所有视觉值必须引用 CSS 变量，禁止硬编码任何颜色、字体大小、圆角等具体数值。**

## Token 架构

```
theme-default.css  ← ACL 语义变量（业务样式的修改入口）
       │
       ├→ --acl-*   业务 CSS 与 Vue 模板
       └→ --vxe-*   表格
```

`fluent-*` 的默认外观来自 Web Components v3 自己的设计令牌（`--colorNeutral*`、`--colorCompound*`）。FAST v2 的 `--accent-*`、`--body-font` 不再驱动这些组件。`theme-default.css` 里实际定义的旧别名只有 `--neutral-foreground-rest`、`--neutral-foreground-hint`、`--neutral-fill-rest`、`--neutral-stroke-rest`。Blazor / 业务样式还引用了其它未定义的 `--neutral-*` 名字，那些靠各自的 fallback。`--neutral-fill-rest` 接到 `--vxe-button-default-bg-color`。

业务色跟随 `--acl-color-primary`。改它不会自动重着色 `fluent-button`。某个 fluent 控件的颜色跟 `theme-default.css` 里该元素已有的规则走：有的覆盖 v3 令牌，有的直接用 `--acl-*`。

## ❌ 禁止写法

```css
/* 禁止：硬编码色值 */
color: #856404;
background: #fff8e1;
border: 1px solid #ffc107;

/* 禁止：Bootstrap 类 */
class="container-fluid btn btn-primary text-danger form-control alert alert-warning"

/* 禁止：随意堆 inline style */
style="margin: 12px; padding: 10px 14px; background: #fff8e1; border: 1px solid #ffc107; ..."
```

## ✅ 正确写法

```css
/* 正确：引用 ACL Token */
color: var(--acl-color-warning-text);
background: var(--acl-color-warning-bg);
border: 1px solid var(--acl-color-warning);
font-size: var(--acl-font-size-base, 12px);
border-radius: var(--acl-btn-border-radius);
```

有复用可能的样式 → 写到 `app.css` 的语义类（`acl-` 前缀），不堆 inline style。

## 状态色 Token 速查表

| 场景 | 前景色 | 文字色 | 背景色 | 悬停背景 |
|------|--------|--------|--------|----------|
| **success** | `--acl-color-success` | `--acl-color-success-text` | `--acl-color-success-bg` | `--acl-color-success-bg-hover` |
| **warning** | `--acl-color-warning` | `--acl-color-warning-text` | `--acl-color-warning-bg` | `--acl-color-warning-bg-hover` |
| **danger**  | `--acl-color-danger`  | `--acl-color-danger-text`  | `--acl-color-danger-bg`  | `--acl-color-danger-bg-hover`  |
| **info**    | `--acl-color-info`    | `--acl-color-info-text`    | `--acl-color-info-bg`    | `--acl-color-info-bg-hover`    |

## 常用 ACL Token 速查

```css
/* 主题色 */
--acl-color-primary        /* 业务主色。不自动重着色 fluent-button */
--acl-color-link           /* 链接色 */

/* 文字 */
--acl-color-text-primary   /* 主文字 */
--acl-color-text-secondary /* 次要文字 */
--acl-color-text-muted     /* 占位/灰色文字 */
--acl-color-text-inverse   /* 反色（白底深色按钮上的文字）*/

/* 背景 */
--acl-color-bg-page        /* 页面底色 */
--acl-color-bg-card        /* 卡片白色 */
--acl-color-bg-hover       /* 悬停灰色 */

/* 边框 */
--acl-color-border         /* 标准边框 */
--acl-color-border-light   /* 浅边框 */

/* 字体 */
--acl-font-size-base       /* 12px */
--acl-font-size-sm         /* 11px */
--acl-font-family

/* 按钮 */
--acl-btn-height           /* 24px */
--acl-btn-font-size        /* 12px */
--acl-btn-border-radius    /* 跟随 --acl-radius-md */
--acl-btn-padding-x

/* 控件与勾选框 (基于 12px 工业紧凑基准) */
--acl-control-height       /* 26px */
--acl-control-font-size    /* 12px */
--acl-control-border-radius/* 跟随 --acl-radius-md */
--acl-checkbox-size        /* 14px (勾选框尺寸) */

/* 表单间距规范 (基于 12px 工业紧凑基准) */
--acl-form-row-gap         /* 8px 表单行间距 (垂直) */
--acl-form-col-gap         /* 12px 表单列间距 (水平) */
--acl-form-item-gap        /* 4px 标签与输入控件纵向间距 */
--acl-form-group-margin    /* 10px 分组外边距 */
--acl-form-fieldset-padding/* 4px 10px 8px 10px (GroupBox/FieldSet 内边距) */
--acl-form-card-padding    /* 8px 10px (Card 内容区内边距) */
```

## Fluent UI Web Components v3

Blazor 在 `Program.cs` 里 `AddFluentUIComponents()`，注册官方 Web Components v3。Blazor、Vue、React 复用同一批自定义元素。`App.razor` 不加载第二份 Web Components 脚本。

### 标签与插槽

使用 `fluent-text-input`、`fluent-textarea`、`fluent-dropdown`、`fluent-listbox`、`fluent-option`、`fluent-checkbox`、`fluent-switch`、`fluent-button`、`fluent-dialog`。

`fluent-button` 与 `fluent-checkbox` 画在宿主上，没有 `::part(control)`。`fluent-text-input` 仍有 `::part(root)` 与 `::part(control)`。`fluent-dropdown` 的内部控件没有暴露的 part，高度用组件上的 v3 间距令牌（`--spacingVertical*`、`--spacingHorizontal*`）和 light DOM `[slot="control"]`。`fluent-checkbox` 与 `fluent-switch` 不渲染默认文字插槽，文字放在控件外，用 id / `aria-labelledby` 关联。

### 按钮 appearance

命令元数据 `EntityCommandMeta.Appearance` 仍写旧名，默认 `stealth`。`PageToolbar.buttonAppearance` 映射到元素属性：

| 元数据 | `fluent-button` 的 `appearance` | 用途 |
|---|---|---|
| `stealth` | `transparent` | 工具栏默认：无背景，悬停显灰 |
| `accent` | `primary` | 强调按钮，少用 |
| `neutral` | `secondary` | 有边框的普通按钮 |
| `lightweight` | `subtle` | 弱化文字按钮 |

Vue / React 模板直接写元素值：`primary`、`secondary`、`transparent`、`subtle`。

### Polyfill

下拉、菜单等弹出层使用原生 [popover](https://developer.mozilla.org/en-US/docs/Web/HTML/Global_attributes/popover)。tooltip、dropdown、combobox 的定位使用 CSS anchor positioning；菜单锚点有组件内的最小回退，不依赖 anchor polyfill。这两项 polyfill 由应用按需引入，组件包不附带。本仓库不加载，验证基线是当前 Edge：

| 能力 | 原生基线 | 本仓库 |
|---|---|---|
| HTML Popover | Chrome / Edge 114、Firefox 125、Safari 17 | 不加载 `@oddbird/popover-polyfill` |
| CSS Anchor Positioning（dropdown、combobox、tooltip） | Chrome / Edge 125、Firefox 147、Safari 26 | 不设置 `window.CSS_ANCHOR_POLYFILL` |
| HTML Focusgroup（菜单、单选、Tab、树的方向键） | 组件内部自动 polyfill | 保持默认，不改用 Base* 类退出 |

插件页不要加这两份 polyfill，也不要再引一份 Web Components 包。本仓库的 Fluent 脚本由 Blazor 库模块加载，`App.razor` 里没有 `setTheme()`。官方要求 CSS anchor polyfill 在该脚本之前并赋值 `window.CSS_ANCHOR_POLYFILL`，popover polyfill 在 `setTheme()` 之后、且仅当没有原生 popover 时加载。低于上表基线的支持不要写进插件页。

## 已有的工具类

```css
/* app.css 中已定义，直接 class 引用 */
.acl-alert-warning   /* 黄色警告提示框 */
.acl-alert-success   /* 绿色成功提示框 */
.acl-alert-danger    /* 红色错误提示框 */
.acl-alert-info      /* 蓝色信息提示框 */
```

## 新增颜色/样式的流程

1. 先查上面的 Token 表，是否已有合适的变量
2. 有 → 直接 `var(--acl-xxx)` 引用
3. 没有 → 在 `theme-default.css` 的 `:root` 里新增 `--acl-` 前缀变量，再引用
4. 有复用价值的样式 → 在 `app.css` 写 `.acl-xxx` 类，不写 inline style

---

## 表格条件样式与 `!important`（`AddRowStyleRule` / `StyleWhen`）

列表行/单元格条件色走 vxe `row-style` / `cell-style`（内联写在 `tr`/`td`）。可见文字在 `.vxe-cell` 里。

**铁律（Host `app.css`）：**

```css
/* ✅ 默认色在 column；cell 继承，条件色才能显出来 */
.vxe-table--render-default .vxe-body--column {
  color: var(--acl-color-text-primary);
}
.vxe-table--render-default .vxe-body--column .vxe-cell {
  color: inherit;
}

/* ❌ 禁止：会盖掉 StyleWhen / 行样式的文字色 */
/* .vxe-body--column .vxe-cell { color: var(--acl-color-text-primary) !important; } */

/* ❌ 禁止：斑马纹 !important 会盖掉行条件底色 */
/* .vxe-body--row:nth-child(even) { background-color: … !important; } */
```

补充：

- `border--full` 会在 column 上用 `background-image` 画底，仅给 `tr` 设 `background-color` 往往看不见；`AclTable` 已把行底色合并进单元格并清 `background-image`。
- 业务模块继续只用 Token + `AddRowStyleRule` / `StyleWhen`，不要为显色再叠 `!important`。
- 完整业务写法见 `acl-plugin-inline-calc-style`。

---

## 🏆 表格行内编辑器 (VXE-Table Cell Editor) & Shadow DOM 避坑避错铁律

### 1. 绝对禁止在 `.vue` 组件内部分散覆写表格行内编辑样式
* **避坑原理**：`AclSelectionField.vue` / `AclSelectionInput.vue` 等控件同时存在于表单（`--acl-control-height`）和表格行内编辑（`--acl-table-row-height`）两种场景。在组件局部 CSS 中微调 Shadow DOM 节点，会破坏 Web Component 内部对齐，引发图标下沉、边框裁剪。
* **铁律**：组件只负责表单尺寸。表格行内编辑器的样式集中在 `theme-default.css` 的 `.acl-editor-overlay`。

### 2. 避免边框被 `vxe-table` 裁剪：使用原生 DOM `.acl-editor-overlay` + `box-shadow: inset`
* **避坑原理**：`vxe-table` 的 `.vxe-cell` 容器带有 `overflow: hidden`，传统的外边框 `border: 1px solid` 的上下边框会被父容器直接切掉。
* **铁律**：编辑器最外层必须包裹原生 DOM `<div class="acl-editor-overlay">`，并在 `.acl-editor-overlay` 上统一使用 `box-shadow: inset 0 0 0 1px var(--acl-color-primary, #0078d4) !important;` 强行向内绘制 4 边高亮框，彻底摆脱 Shadow DOM 封闭边界与表格裁剪。

### 3. 行内编辑器里的 `fluent-*`
沿用 `theme-default.css` 里已有的 `.acl-editor-overlay .acl-lookup-fluent-field`：`::part(root)` 做 flex 居中；`::part(control)` 的高度、字号和光学 padding 以该文件为准。输入框标签是 `fluent-text-input`。按钮没有 `::part(control)`，用宿主上的 `.acl-lookup-fluent-btn` 对齐。不要再写 `fluent-text-field` 或 `--base-height-multiplier`。

---

## 图标规范（内网离线 Iconify）

1. **统一使用 `fluent:` 图标**：在菜单（`MenuIcon`）、命令（`[Command(Icon = ...)]`）和前端 `<iconify-icon>` 中统一使用 Fluent System Icons 命名（格式 `fluent:<kebab-name>-<size>-<regular|filled|light|color>`，如 `fluent:add-16-regular`）。
2. **禁止外网 CDN**：本项目面向内网环境部署，`App.razor` 已将 `window.IconifyProviders` 指向本机 `/api/icons`（由 `ACLPlugins.Host/Services/LocalIconifyEndpoint.cs` 从 `Microsoft.FluentUI.AspNetCore.Components.Icons.*` 程序集动态解析）。禁止在插件或前端引入 `api.iconify.design`、`unpkg.com`、`jsdelivr.net` 等外网链接。
3. **新增非 Fluent 图标集 / 自定义 SVG**：所有 `fluent:*` 图标已全量覆盖，无需配置。若确需引入其他图标库（如 `mdi:`）或自定义 SVG，将离线 JSON / SVG 放入宿主本地资源并在 `LocalIconifyEndpoint.cs` 中按前缀扩展，不要在业务页面散落手写大段 inline `<svg>`。
