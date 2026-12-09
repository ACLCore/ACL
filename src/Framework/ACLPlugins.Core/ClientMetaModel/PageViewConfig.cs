using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using ACLPlugins.Abstractions;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel.Rules;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.UI.Definition.ClientMetaModel
{
    public enum QueryOperatorType
    {
        Equal = 0,
        NotEqual = 1,
        GreaterThan = 2,
        GreaterThanOrEqual = 3,
        LessThan = 4,
        LessThanOrEqual = 5,
        Like = 6,
        StartsWith = 7,
        EndsWith = 8,
        In = 9
    }

    public class EntityPropertyMeta
    {
        public string PropertyName { get; set; }
        public string Label { get; set; }
        public bool IsReadonly { get; set; }
        public bool IsReadonlyOnUpdate { get; set; }
        public bool IsReadonlyOnInsert { get; set; }
        public bool IsFixedColumn { get; set; }
        /// <summary>是否为树形表格展开列（承载折叠图标与层级缩进）</summary>
        public bool IsTreeNode { get; set; }
        public string EditorType { get; set; } = "Text";
        public QueryOperatorType QueryOperator { get; set; } = QueryOperatorType.Equal;
        public int RowSpan { get; set; } = 1;
        public int ColSpan { get; set; } = 1;
        /// <summary>表单中的指定行位置 (1-indexed)</summary>
        public int? Row { get; set; }
        /// <summary>表单中的指定列位置 (1-indexed)</summary>
        public int? Column { get; set; }
        /// <summary>表单逻辑分组名称（按分组在弹窗中渲染分段标题与分割线）</summary>
        public string? Group { get; set; }
        /// <summary>表单逻辑分组呈现风格 (Line, GroupBox, Card, Divider, Plain)</summary>
        public string? GroupStyle { get; set; }
        public bool IsRequired { get; set; }
        public bool SearchOnEnter { get; set; } = false; // 是否在回车(输入框)或值改变(下拉框)时触发查询
        /// <summary>列表中合并本列连续相同的非空值；只影响显示。</summary>
        public bool MergeCells { get; set; }
        public bool IsSortable { get; set; } = true;
        public string Align { get; set; } = "";
        public bool IsMultiSelect { get; set; }
        /// <summary>浏览器自动记忆与填充 (autocomplete)，默认 off</summary>
        public string AutoComplete { get; set; } = "off";
        /// <summary>输入框最大宽度 (如 "320px"、"280px")</summary>
        public string? MaxWidth { get; set; }
        /// <summary>表格列初始宽度 (像素数值，如 120、160)</summary>
        public int? Width { get; set; }
        /// <summary>表格列最小宽度 (像素数值，如 60、80)</summary>
        public int? MinWidth { get; set; }
        /// <summary>格式化字符串（如 "yyyy-MM-dd HH:mm:ss"、"yyyy-MM-dd"、"N2"、"N4"、"0.00"、"C2"、"P2" 等）</summary>
        public string? Format { get; set; }

        /// <summary>枚举选项列表 (Key, Value, Label)</summary>
        public List<ACLPlugins.Abstractions.Extensions.EnumOption>? EnumOptions { get; set; }

        public SelectionBindingMetadata? Selection { get; set; }

        /// <summary>依赖的上游字段：任一为空时本字段不可选，上游变更时本字段被清空。</summary>
        public List<string>? DependsOn { get; set; }

        /// <summary>
        /// 字段值变更前的确认提示。非空时前端在覆盖旧值前弹出确认框；
        /// 用户取消则保留原值且不清空依赖字段。
        /// </summary>
        public string? ConfirmOnChange { get; set; }

        /// <summary>新建时的初始值。可为 "@today" / "@now" 这类动态 token。</summary>
        public object? DefaultValue { get; set; }

        /// <summary>是否声明过默认值（用于区分"默认值是 null"与"没有默认值"）。</summary>
        public bool HasDefaultValue { get; set; }

        /// <summary>动态 UI 行为规则（Visible / Readonly / Required / Disabled / Alert / Style）。</summary>
        public List<UiBehaviorRule> DynamicRules { get; set; } = new();

        /// <summary>字段校验规则（Regex / Range / MinLength / MaxLength）。</summary>
        public List<UiValidationRuleMeta> ValidationRules { get; set; } = new();

        /// <summary>按条件切换编辑器（首条命中）。</summary>
        public List<UiEditorSwitchRuleMeta> EditorSwitchRules { get; set; } = new();

        /// <summary>Build 时从各规则 AST 提取的依赖字段（含 DependsOn）。</summary>
        public List<string> RuleDependencies { get; set; } = new();

        /// <summary>自定义单元格 Vue 地址（插件 wwwroot）。有值时表格按该组件渲染，不再用内置编辑器。</summary>
        public string? CellComponent { get; set; }

        /// <summary>
        /// 超链接列的目标地址模板，用 <c>{字段名}</c> 占位（如 <c>/workflow/trace/{Id}</c>）。
        /// 有值时该列渲染为可点击链接且不可行内编辑。
        /// </summary>
        public string? LinkUrlTemplate { get; set; }

        /// <summary>页签标题模板，占位写法同 <see cref="LinkUrlTemplate"/>。留空则用列标签加单元格值。</summary>
        public string? LinkTitleTemplate { get; set; }

        /// <summary>链接打开方式（tab / self / blank），默认 tab。</summary>
        public string? LinkTarget { get; set; }

        /// <summary>字段辅助提示（非空时前端在 Label 或列头渲染 ⓘ 图标）</summary>
        public string? Tooltip { get; set; }

        /// <summary><see cref="Tooltip"/> 别名（推荐使用）</summary>
        public string? Info { get => Tooltip; set => Tooltip = value; }

        /// <summary>InfoLabel 提示卡片弹出方向（top / bottom / left / right，默认 top）</summary>
        public string? InfoPlacement { get; set; } = "top";

        /// <summary>便捷获取首条 Visible 条件。</summary>
        public UiConditionRule? VisibleRule => DynamicRules.Find(r => r.Behavior == UiBehaviorType.Visible)?.Condition;
    }

    /// <summary>超链接列的打开方式</summary>
    public enum LinkTarget
    {
        /// <summary>宿主页签内打开（默认，保留左侧菜单与已开页签）</summary>
        Tab,

        /// <summary>当前页内跳转</summary>
        Self,

        /// <summary>浏览器新窗口</summary>
        Blank
    }

    /// <summary>InfoLabel 提示卡片弹出方向（默认 Top）</summary>
    public enum InfoPlacement
    {
        Top,
        Bottom,
        Left,
        Right
    }

    /// <summary>
    /// 动态默认值 token。静态 JSON 无法表达"今天"，故以标记下发，由前端在新建时求值。
    /// </summary>
    public sealed class DefaultValueToken
    {
        public string Token { get; }

        internal DefaultValueToken(string token) => Token = token;

        public override string ToString() => Token;
    }

    /// <summary>内置动态默认值。</summary>
    public static class DefaultValues
    {
        /// <summary>当天日期（yyyy-MM-dd）</summary>
        public static readonly DefaultValueToken Today = new("@today");

        /// <summary>当前时刻（yyyy-MM-dd HH:mm:ss）</summary>
        public static readonly DefaultValueToken Now = new("@now");
    }

    public class EntityChildMeta
    {
        public string PropertyName { get; set; }
        public string Label { get; set; }
        public string ChildEntityName { get; set; }

        /// <summary>
        /// 子表 UI 使用的 ViewCode。空则按 <see cref="ChildEntityName"/> 取默认 PageView。
        /// 数据 CRUD 仍走子实体名；仅元数据/列编辑性可按 ViewCode 区分（如送样只读、化验可编）。
        /// </summary>
        public string? ViewCode { get; set; }

        /// <summary>
        /// 前端子表查询 filter 用的字段名。多数是子实体指向父行 Id 的外键
        ///（来自 <see cref="ReferenceType.Parent"/> 的 RefId）；也可以是子表页
        /// <c>UseFilterParameter</c> 声明的过滤参数名（如组织页的 <c>OrgRowId</c>），
        /// 由子表 <c>OnQuerying</c> 把当前行 Id 换成实际过滤值。勿用父实体名 + "Id" 猜测。
        /// </summary>
        public string? ParentField { get; set; }

        /// <summary>
        /// 为 true 时，随父保存的子表只出现在列表页布局，不进入新增/编辑弹窗。
        /// 弹窗只用来快速新增/修改父记录、子表在列表页签里维护时用这个。
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool HideInDialog { get; set; }

        /// <summary>
        /// 为 true 时是附加子表：列表页下方的关系页签，自己增删改，不进弹窗，也不随父记录提交。
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Attached { get; set; }
    }

    /// <summary>表单逻辑分组呈现风格</summary>
    public enum GroupStyle
    {
        /// <summary>导轨指示线条（当前默认）：左侧强调色竖条 + 粗体标题 + 浅灰延伸贯通线</summary>
        Line = 0,

        /// <summary>经典包围框（WPF GroupBox / HTML FieldSet）：四周闭合细边框，标题嵌入在顶部边框线中</summary>
        GroupBox = 1,

        /// <summary>FieldSet 别名（等同于 GroupBox）</summary>
        FieldSet = 1,

        /// <summary>现代卡片盒子（Card）：圆角浅底卡片容器，带独立标题栏与内边距</summary>
        Card = 2,

        /// <summary>极简横线穿透（Divider）：细横线水平穿透切分，文字居左横切，无左侧指示竖条</summary>
        Divider = 3,

        /// <summary>纯净无框（Plain）：仅保留标题文字与间距，无边框背景与装饰线条</summary>
        Plain = 4
    }

    /// <summary>表单逻辑分组配置元数据</summary>
    public class ViewGroupMeta
    {
        /// <summary>分组名称（作为标题显示）</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>分组展示风格</summary>
        public GroupStyle Style { get; set; } = GroupStyle.Line;

        /// <summary>分组自定义 CSS 网格列定义（如 "1fr 1fr", "120px 1fr"），优先级高于表单级列配置</summary>
        public string? ColumnDefinitions { get; set; }

        /// <summary>分组独立列数</summary>
        public int? FormColumns { get; set; }

        /// <summary>是否支持可折叠</summary>
        public bool Collapsible { get; set; }

        /// <summary>默认是否折叠（Collapsible 为 true 时有效）</summary>
        public bool DefaultCollapsed { get; set; }

        /// <summary>分组副标题或业务说明提示文字</summary>
        public string? Description { get; set; }

        /// <summary>自定义 CSS 类名</summary>
        public string? CustomClass { get; set; }

        /// <summary>自定义内联样式</summary>
        public string? CustomStyle { get; set; }
    }

    /// <summary>布局节点类型。</summary>
    public enum LayoutNodeKind
    {
        Stack,
        Row,
        ColumnGroup,
        Column,
        Splitter,
        Content
    }

    /// <summary>布局内容槽类型（可扩展，不限于实体表）。</summary>
    public enum LayoutContentKind
    {
        Master,
        Child,
        ChildrenOf,
        /// <summary>自定义面板：按 ScriptUrl 加载 Vue/组件，可放扫描结果、图表等任意模块。</summary>
        Panel,
        /// <summary>嵌入另一张 PageView（按宿主行绑定字段加载）。</summary>
        Part
    }

    /// <summary>
    /// 页面布局节点：容器（Stack/Row/Column…）与内容（Content）分离。
    /// 内容槽开放：Master / Child / ChildrenOf / Panel，开发者按需塞入格子。
    /// </summary>
    public class LayoutNodeMeta
    {
        /// <summary>见 <see cref="LayoutNodeKind"/>。</summary>
        public string Kind { get; set; } = nameof(LayoutNodeKind.Stack);
        /// <summary>尺寸：* / 2* / Auto / 55%</summary>
        public string? Size { get; set; }
        /// <summary>见 <see cref="LayoutContentKind"/>（仅 Content 节点）。</summary>
        public string? Content { get; set; }
        /// <summary>关联的子表名（Child / ChildrenOf 必填）：实体列表属性名，或 AttachChild 声明的名字</summary>
        public string? ChildProperty { get; set; }
        /// <summary>
        /// ChildrenOf 时指定子实体上的下级列表属性名（如 Buttons）。
        /// 为空则展示该子实体的全部下级（多个时 Tabs）。
        /// </summary>
        public string? GrandchildProperty { get; set; }
        /// <summary>
        /// 子表等值过滤（仅 Child）。为 null 时不序列化，旧布局输出不变。
        /// </summary>
        public LayoutChildFilter? ChildFilter { get; set; }
        /// <summary>呈现方式：Tabs（多子页签）</summary>
        public string? Presentation { get; set; }
        /// <summary>Panel 槽逻辑名（可选，便于调试与组件自识别）。</summary>
        public string? PanelKey { get; set; }
        /// <summary>Panel 槽组件地址（.vue / .js），由前端异步加载。</summary>
        public string? ScriptUrl { get; set; }
        /// <summary>Panel / 过滤后的 Child 页签标题（可选）。</summary>
        public string? Title { get; set; }
        /// <summary>Part 槽目标 ViewCode。</summary>
        public string? ViewCode { get; set; }
        /// <summary>Part 槽：宿主行上作为 recordId 的字段名。</summary>
        public string? BindField { get; set; }
        /// <summary>Part 槽：从宿主行带入 context 的字段名。</summary>
        public List<string> PassFields { get; set; } = new();
        public List<LayoutNodeMeta> Nodes { get; set; } = new();
    }

    /// <summary>子表行等值过滤。Field 为子实体属性名，Value 为 OData 等值字面量（数字枚举写数字）。</summary>
    public sealed class LayoutChildFilter
    {
        public string Field { get; set; } = "";
        public string Value { get; set; } = "";
    }

    /// <summary>目标页认领的打开规则：scope + key → ViewCode，从来源行取 id 与 context。</summary>
    public class ViewRouteKeyMeta
    {
        public string Scope { get; set; } = string.Empty;
        public int Key { get; set; }
        public string IdProperty { get; set; } = "Id";
        public List<string> Pass { get; set; } = new();
        public string ViewCode { get; set; } = string.Empty;
    }


    public class EntityCommandMeta
    {
        public SelectionBindingMetadata? Selection { get; set; }

        public string Code { get; set; }
        public string Label { get; set; }
        public string Icon { get; set; } = "";
        public string Appearance { get; set; } = "stealth";
        public string ScriptUrl { get; set; }
        
        public string BuiltInAction { get; set; }
        public bool RequireParent { get; set; }

        /// <summary>
        /// 命令操作的中文描述说明（如展示在角色权限分配开关列表的副标题说明中）。
        /// </summary>
        public string? Description { get; set; }

        /// <summary>
        /// 须在 Blazor 页面会话上执行（HostUI.dispatchCommand）。无自定义 JS 时前端按此派发。
        /// </summary>
        public bool RequiresBlazorCircuit { get; set; }

        /// <summary>
        /// 权限编码（如 CMD.SupplierManager.Supplier.SyncErp）。请求级按登录人过滤工具栏，勿写入全局 ViewMeta 缓存。
        /// SaveData 的编码是「修改已有行」(CMD.{Module}.{Entity}.Save)，不是「能否点保存」。
        /// </summary>
        public string? PermissionCode { get; set; }

        /// <summary>
        /// 是否允许匿名执行（无需权限校验）。
        /// </summary>
        public bool AllowAnonymous { get; set; }

        /// <summary>
        /// 所属按钮分组编码。同一编码的命令在工具栏收成一个下拉，空则单独一个按钮。
        /// </summary>
        public string? Group { get; set; }
    }

    /// <summary>工具栏下拉分组。成员是带同一 <see cref="EntityCommandMeta.Group"/> 的命令。</summary>
    public class CommandGroupMeta
    {
        public string Code { get; set; } = "";
        public string Label { get; set; } = "";
        public string Icon { get; set; } = "";
        public string Appearance { get; set; } = "stealth";
    }

    public class SortRuleMeta
    {
        public string PropertyName { get; set; } = string.Empty;
        public bool IsAscending { get; set; } = false;
    }

    /// <summary>点「新增」时空白行插入的位置。</summary>
    public enum NewRowPosition
    {
        /// <summary>当前列表的第一行。</summary>
        First = 0,
        /// <summary>当前列表的最后一行。</summary>
        Last = 1
    }

    /// <summary>
    /// 页面新增与修改的交互编辑模式
    /// </summary>
    public enum EditMode
    {
        /// <summary>行内编辑（原地在表格单元格直接修改，工具栏批量保存）</summary>
        Inline = 0,
        /// <summary>弹窗编辑（弹出 Modal 表单对话框，单条确定落库）</summary>
        Dialog = 1,
        /// <summary>页签编辑（顶栏多标签新开 Tab，整屏单据页编辑，支持主从一体）</summary>
        Tab = 2
    }

    /// <summary>列表左侧过滤树。前端点击后追加 <c>{FilterParameter} eq {id}</c>。</summary>
    public class ListFilterTreeMeta
    {
        public string EntityName { get; set; } = string.Empty;
        public string ParentField { get; set; } = "ParentId";
        public string LabelField { get; set; } = "Name";
        public string ValueField { get; set; } = "Id";
        public string FilterParameter { get; set; } = "treeCategoryId";
        public string RootParentValue { get; set; } = "0";
        public string Title { get; set; } = "分类";
        public bool EnabledOnly { get; set; } = true;
    }

    public class EntityViewMeta
    {
        public IEnumerable<string> BoundLookupKeys() => Properties.Concat(ListProperties)
            .Concat(DetailProperties).Concat(QueryProperties).Concat(ImportProperties)
            .Select(property => property.Selection?.SourceKey)
            .OfType<string>().Where(key => !string.IsNullOrWhiteSpace(key))
            .Distinct(StringComparer.Ordinal);
        public string EntityName { get; set; }

        /// <summary>页名。打开、嵌入、保存校验用它。空则等于 <see cref="EntityName"/>。</summary>
        public string ViewCode { get; set; } = string.Empty;

        /// <summary>
        /// 页面业务配置标识。
        /// 由 <c>UsePageConfig</c> 写入；抽屉与发号按此键对齐编码规则，勿与 ViewCode 混用。
        /// </summary>
        public string PageCode { get; set; } = string.Empty;

        /// <summary>当前页是否声明了单号编码规则（前端新增时据此发号并写入单号字段）。</summary>
        public bool HasNumberRule { get; set; }

        /// <summary>是否在 OnGlobal 里显式写了 ViewCode（与默认等于实体名区分）。</summary>
        public bool ViewCodeIsExplicit { get; set; }

        /// <summary>内容视图/记录页：按 id 拉一行，画内联表单。</summary>
        public bool IsContentView { get; set; }

        /// <summary>兼容属性：与 <see cref="IsContentView"/> 双向映射。</summary>
        public bool IsRecordView
        {
            get => IsContentView;
            set => IsContentView = value;
        }

        /// <summary>
        /// 关联的表单编辑 ContentView 类型（由 EditWith 注册）。
        /// </summary>
        [JsonIgnore]
        public Type? EditContentViewType { get; set; }

        /// <summary>
        /// 列表打开记录/内容页时用的 ViewCode。空则 Tab 模式用本页 ViewCode，画本页 OnDetails。
        /// </summary>
        public string RecordViewCode { get; set; } = string.Empty;

        /// <summary>由 <see cref="ViewBuilder{TEntity}.Silent"/> 写入：不进菜单、免进页权。</summary>
        public bool IsPart { get; set; }

        public List<ViewRouteKeyMeta> RouteKeys { get; set; } = new();

        /// <summary>
        /// 所属插件模块（无 ACLPlugins. 前缀），用于生成 CMD.{Module}.{Entity}.{Action}。
        /// </summary>
        public string ModuleKey { get; set; } = string.Empty;

        /// <summary>模块编码（程序集名，如 ACLPlugins.Material），对齐 SysModule.ModuleCode</summary>
        public string ModuleCode { get; set; } = string.Empty;

        /// <summary>视图配置源码类名，如 MItemPageView</summary>
        public string PageViewClass { get; set; } = string.Empty;

        public string DomainName { get; set; }

        /// <summary>新增与修改的编辑模式（行内/弹窗/页签，默认行内 Inline）</summary>
        public EditMode EditMode { get; set; } = EditMode.Inline;

        public bool IsFormEdit
        {
            get => EditMode == EditMode.Dialog;
            set => EditMode = value ? EditMode.Dialog : EditMode.Inline;
        }

        public bool ShowAuditProperties { get; set; } = false;
        public int FormColumns { get; set; } = 2;
        /// <summary>表单 CSS grid-template-columns（如 "1fr 2fr" 或 "160px 1fr"）</summary>
        public string? ColumnDefinitions { get; set; }
        /// <summary>表单全局默认分组风格（默认 Line 导轨线条）</summary>
        public GroupStyle DefaultGroupStyle { get; set; } = GroupStyle.Line;
        /// <summary>表单逻辑分组配置元数据列表</summary>
        public List<ViewGroupMeta> Groups { get; set; } = new List<ViewGroupMeta>();
        /// <summary>查询栏 CSS grid-template-columns（如 "1fr 1fr 1fr 1fr" 或 "200px 240px 180px 1fr"）</summary>
        public string? QueryColumnDefinitions { get; set; }
        public string? DialogWidth { get; set; }
        /// <summary>表单弹窗高度（如 "560px"），用于避免出现滚动条</summary>
        public string? DialogHeight { get; set; }
        /// <summary>列表数据行高度（像素）。未设置时前端使用标准行高 24。</summary>
        public int? ListRowHeight { get; set; }
        /// <summary>列表行条件样式规则（按顺序匹配首条命中）。</summary>
        public List<RowStyleRuleMeta> RowStyleRules { get; set; } = new();

        /// <summary>视图级计算字段（不参与持久化）。</summary>
        public List<UiComputedFieldMeta> ComputedFields { get; set; } = new();

        /// <summary>列表行变更时加载的客户端脚本（export onCellChange）。</summary>
        public List<string> ClientScripts { get; set; } = new();
        
        // Custom Commands
        public List<EntityCommandMeta> Commands { get; set; } = new List<EntityCommandMeta>();

        /// <summary>工具栏下拉分组。没有可见命令的分组不会发给前端。</summary>
        public List<CommandGroupMeta> CommandGroups { get; set; } = new List<CommandGroupMeta>();
        
        public List<EntityPropertyMeta> QueryProperties { get; set; } = new List<EntityPropertyMeta>();
        [JsonIgnore]
        public List<EntityPropertyMeta> FilterProperties => QueryProperties;
        public List<EntityPropertyMeta> ListProperties { get; set; } = new List<EntityPropertyMeta>();
        public List<EntityPropertyMeta> DetailProperties { get; set; } = new List<EntityPropertyMeta>();
        /// <summary>导入列。未配置时通用导入回退到表单可写标量字段。</summary>
        public List<EntityPropertyMeta> ImportProperties { get; set; } = new List<EntityPropertyMeta>();

        /// <summary>导入时按这些列认出已有记录并修改。为空则只新增。</summary>
        [JsonIgnore]
        public List<string> ImportMatchProperties { get; set; } = new();

        /// <summary>插件 wwwroot/Templates 下的导入模板文件名。为空则按导入列生成表头。</summary>
        [JsonIgnore]
        public string? ImportTemplateFile { get; set; }
        
        // Legacy flat list for backward compatibility with frontend if needed temporarily, but we'll migrate to the split lists.
        public List<EntityPropertyMeta> Properties { get; set; } = new List<EntityPropertyMeta>();
        
        public List<EntityChildMeta> Children { get; set; } = new List<EntityChildMeta>();

        /// <summary>
        /// 可选页面布局树。未设置时前端沿用默认：上主表 + 下子表（多子 Tabs）。
        /// </summary>
        public LayoutNodeMeta? Layout { get; set; }

        /// <summary>
        /// 列表是否显示勾选列。默认 false：单击行即可选中当前行；需要批量多选时再 <c>View.ShowCheckbox()</c>。
        /// </summary>
        public bool ShowCheckbox { get; set; } = false;
        public bool ShowSeq { get; set; } = true;

        /// <summary>作为子表页签显示时也渲染本页 OnQuery 的查询栏（默认子表不显示查询栏，只按父行过滤）。</summary>
        public bool ShowQueryInChildTab { get; set; }
        /// <summary>未选中主记录时也渲染子表外壳和列头；数据与写操作仍等待父键。</summary>
        public bool ShowChildrenWhenUnselected { get; set; }
        /// <summary>
        /// 列表允许拖拽行。扁平表只重写 <c>SortOrder</c>；
        /// 与 <see cref="TreeGrid"/> 同时开启时，跨级拖拽会改 <c>ParentId</c> 并重排同级 <c>SortOrder</c>（Taxonomy 术语树）。
        /// </summary>
        public bool AllowRowDrag { get; set; }

        /// <summary>
        /// 点「新增」时空白行插在第一行还是最后一行。
        /// 未设置时主表和子表都插在第一行。主表读本页，子表读子页面自己的配置。
        /// </summary>
        public NewRowPosition? NewRowPosition { get; set; }

        public string? DefaultSortField { get; set; }
        public bool IsAscending { get; set; } = false;
        public List<SortRuleMeta> DefaultSortRules { get; set; } = new List<SortRuleMeta>();
        /// <summary>显式 <c>View.EagerLoad</c> 声明、查询时自动带出的属性（与 BindChild 无关）。</summary>
        public List<string> EagerLoadProperties { get; set; } = new List<string>();

        /// <summary>列表左侧分类树。点击后把 treeCategoryId 并进 filter。</summary>
        public ListFilterTreeMeta? FilterTree { get; set; }

        /// <summary>主表树形表格配置。与 <see cref="FilterTree"/> 数据源不同。</summary>
        public TreeGridMeta? TreeGrid { get; set; }

        /// <summary>
        /// 本页在 OnQuerying 里自己读的过滤参数（不是实体字段）。
        /// 网关把这些条件交给 OnQuerying，不交给通用 FilterParser；地址栏同名参数由列表自动带上。
        /// </summary>
        public List<string> FilterParameters { get; set; } = new List<string>();

        /// <summary>页签增加通用「附件」。任意实体 View.UseAttachments() 即可。</summary>
        public bool ShowAttachments { get; set; }

        /// <summary>
        /// 是否采用服务端排序（默认 false，走客户端排序）
        /// </summary>
        public bool IsServerSort { get; set; } = false;

        /// <summary>
        /// 浅拷贝后替换命令列表，避免按用户过滤时改到 <see cref="PageViewLocator"/> 的静态缓存。
        /// </summary>
        public EntityViewMeta CloneWithCommands(List<EntityCommandMeta> commands)
        {
            var clone = (EntityViewMeta)MemberwiseClone();
            clone.Commands = commands;
            var usedGroups = new HashSet<string>(
                commands.Select(c => c.Group).Where(code => !string.IsNullOrEmpty(code))!,
                StringComparer.Ordinal);
            clone.CommandGroups = (CommandGroups ?? new List<CommandGroupMeta>())
                .Where(group => usedGroups.Contains(group.Code))
                .ToList();
            return clone;
        }
    }

    public class PropertyBuilder<TEntity, TProperty>
    {
        private readonly EntityPropertyMeta _meta;

        public PropertyBuilder(EntityPropertyMeta meta)
        {
            _meta = meta;
        }

        /// <summary>获取内部属性元数据</summary>
        public EntityPropertyMeta Meta => _meta;

        public SelectionBuilder<TEntity, TProperty> BindDataSource<TSource>()
            where TSource : ACLPlugins.UI.Definition.DataSources.FieldDataSource
            => new(_meta, typeof(TSource));
        public SelectionBuilder<TEntity,TProperty> BindDataSource(string sourceKey) => new(_meta,sourceKey);


        public PropertyBuilder<TEntity, TProperty> SetColSpan(int columnSpan)
        {
            _meta.ColSpan = columnSpan;
            return this;
        }

        /// <summary>指定在表单弹窗中的精确网格位置（行、列、跨列数）</summary>
        public PropertyBuilder<TEntity, TProperty> HasPosition(int row, int column, int colSpan = 1)
        {
            _meta.Row = row;
            _meta.Column = column;
            _meta.ColSpan = colSpan;
            return this;
        }

        /// <summary>指定表单位置所在行 (1-indexed)</summary>
        public PropertyBuilder<TEntity, TProperty> AtRow(int row)
        {
            _meta.Row = row;
            return this;
        }

        /// <summary>指定表单位置所在列 (1-indexed)</summary>
        public PropertyBuilder<TEntity, TProperty> AtColumn(int column)
        {
            _meta.Column = column;
            return this;
        }

        /// <summary>指定跨列数 (ColSpan)</summary>
        public PropertyBuilder<TEntity, TProperty> HasColSpan(int colSpan)
        {
            _meta.ColSpan = colSpan;
            return this;
        }

        /// <summary>网格布局：指定行位置 (1-indexed)</summary>
        public PropertyBuilder<TEntity, TProperty> GridRow(int row)
        {
            _meta.Row = row;
            return this;
        }

        /// <summary>网格布局：指定列位置 (1-indexed)</summary>
        public PropertyBuilder<TEntity, TProperty> GridColumn(int col)
        {
            _meta.Column = col;
            return this;
        }

        /// <summary>网格布局：指定跨行数 (RowSpan)</summary>
        public PropertyBuilder<TEntity, TProperty> GridRowSpan(int rowSpan)
        {
            _meta.RowSpan = rowSpan;
            return this;
        }

        /// <summary>网格布局：指定跨列数 (ColumnSpan)</summary>
        public PropertyBuilder<TEntity, TProperty> GridColSpan(int colSpan)
        {
            _meta.ColSpan = colSpan;
            return this;
        }

        /// <summary>网格布局：指定跨列数 (ColSpan)</summary>
        public PropertyBuilder<TEntity, TProperty> ColSpan(int colSpan) => GridColSpan(colSpan);

        /// <summary>表单逻辑分组名称（按分组在弹窗中渲染分段标题与分割线）</summary>
        public PropertyBuilder<TEntity, TProperty> Group(string groupName)
        {
            _meta.Group = groupName;
            return this;
        }

        /// <summary>表单逻辑分组名称及展示风格</summary>
        public PropertyBuilder<TEntity, TProperty> Group(string groupName, GroupStyle style)
        {
            _meta.Group = groupName;
            _meta.GroupStyle = style.ToString();
            return this;
        }

        /// <summary>指定分组显示风格</summary>
        public PropertyBuilder<TEntity, TProperty> GroupStyle(GroupStyle style)
        {
            _meta.GroupStyle = style.ToString();
            return this;
        }

        /// <summary>指定格式化字符串（如 "yyyy-MM-dd HH:mm:ss"、"yyyy-MM-dd"、"N2"、"N4"、"0.00"、"C2"、"P2" 等）</summary>
        public PropertyBuilder<TEntity, TProperty> Format(string format)
        {
            _meta.Format = format;
            return this;
        }

        /// <summary>保持 DateTime 的 UTC 时区换算，但仅按系统全局日期格式显示日期部分（不硬编码具体国家格式）。</summary>
        public PropertyBuilder<TEntity, TProperty> ShowDateOnly()
        {
            _meta.Format = ACLPlugins.Abstractions.Time.SiteTimeFormats.DateOnly;
            return this;
        }

        /// <summary>保持 DateTime 的 UTC 时区换算，但仅显示时分秒（跟随全局 12/24 小时制）。</summary>
        public PropertyBuilder<TEntity, TProperty> ShowTimeOnly()
        {
            _meta.Format = ACLPlugins.Abstractions.Time.SiteTimeFormats.TimeOnly;
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> Label(string label)
        {
            _meta.Label = label;
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> Header(string label) => Label(label);

        /// <summary>合并列表中本列连续相同的非空值。</summary>
        public PropertyBuilder<TEntity, TProperty> MergeCells(bool enabled = true)
        {
            _meta.MergeCells = enabled;
            return this;
        }

        /// <summary>字段辅助提示（前端渲染 ⓘ 图标，默认上方 top 弹出）</summary>
        public PropertyBuilder<TEntity, TProperty> Info(string info, InfoPlacement placement = ClientMetaModel.InfoPlacement.Top)
        {
            _meta.Tooltip = info;
            _meta.InfoPlacement = placement.ToString().ToLowerInvariant();
            return this;
        }

        /// <summary>字段辅助提示（前端渲染 ⓘ 图标，字符串指定方向：top/bottom/left/right）</summary>
        public PropertyBuilder<TEntity, TProperty> Info(string info, string placement)
        {
            _meta.Tooltip = info;
            _meta.InfoPlacement = string.IsNullOrWhiteSpace(placement) ? "top" : placement.ToLowerInvariant();
            return this;
        }

        /// <summary>设置 InfoLabel 提示卡片弹出方向（top/bottom/left/right，默认 top）</summary>
        public PropertyBuilder<TEntity, TProperty> InfoPlacement(InfoPlacement placement)
        {
            _meta.InfoPlacement = placement.ToString().ToLowerInvariant();
            return this;
        }

        /// <summary>设置 InfoLabel 提示卡片弹出方向（top/bottom/left/right，默认 top）</summary>
        public PropertyBuilder<TEntity, TProperty> InfoPlacement(string placement)
        {
            _meta.InfoPlacement = string.IsNullOrWhiteSpace(placement) ? "top" : placement.ToLowerInvariant();
            return this;
        }

        /// <summary><see cref="Info(string, InfoPlacement)"/> 别名</summary>
        public PropertyBuilder<TEntity, TProperty> Tooltip(string tooltip, InfoPlacement placement = ClientMetaModel.InfoPlacement.Top) => Info(tooltip, placement);

        public PropertyBuilder<TEntity, TProperty> FixColumn()
        {
            _meta.IsFixedColumn = true;
            return this;
        }

        /// <summary>标记此列为树形展开列（承载折叠图标与层级缩进）。</summary>
        public PropertyBuilder<TEntity, TProperty> AsTreeNode(bool isTreeNode = true)
        {
            _meta.IsTreeNode = isTreeNode;
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> Readonly(bool isReadonly = true)
        {
            _meta.IsReadonly = isReadonly;
            return this;
        }

        /// <summary>修改/编辑时只读（新增时可编辑）</summary>
        public PropertyBuilder<TEntity, TProperty> ReadonlyOnUpdate(bool isReadonlyOnUpdate = true)
        {
            _meta.IsReadonlyOnUpdate = isReadonlyOnUpdate;
            return this;
        }

        /// <summary>新增时只读（修改/编辑时可编辑）</summary>
        public PropertyBuilder<TEntity, TProperty> ReadonlyOnInsert(bool isReadonlyOnInsert = true)
        {
            _meta.IsReadonlyOnInsert = isReadonlyOnInsert;
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> Required(bool isRequired = true)
        {
            _meta.IsRequired = isRequired;
            return this;
        }

        /// <summary>
        /// 统一设置宽度（同时作用于表格列宽与表单输入控件最大宽度）
        /// </summary>
        /// <param name="widthPx">宽度（像素值，如 120）</param>
        public PropertyBuilder<TEntity, TProperty> Width(int widthPx)
        {
            _meta.Width = widthPx;
            _meta.MaxWidth = $"{widthPx}px";
            return this;
        }

        /// <summary>
        /// 统一设置宽度（同时设置初始宽度与最小宽度下限）
        /// </summary>
        /// <param name="widthPx">初始宽度（像素值，如 120）</param>
        /// <param name="minWidthPx">最小宽度下限（像素值，如 60）</param>
        public PropertyBuilder<TEntity, TProperty> Width(int widthPx, int minWidthPx)
        {
            _meta.Width = widthPx;
            _meta.MinWidth = minWidthPx;
            _meta.MaxWidth = $"{widthPx}px";
            return this;
        }

        /// <summary>
        /// 单独设置最小宽度下限（像素数值，如 50、60）
        /// </summary>
        public PropertyBuilder<TEntity, TProperty> MinWidth(int minWidthPx)
        {
            _meta.MinWidth = minWidthPx;
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> Sortable(bool isSortable = true)
        {
            _meta.IsSortable = isSortable;
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> Unsortable()
        {
            _meta.IsSortable = false;
            return this;
        }

        // =========================================================================
        // 1. 🎨 UI 表现形态 (As... 系列)
        // =========================================================================

        /// <summary>渲染为复选框/勾选框（Fluent Checkbox）</summary>
        public PropertyBuilder<TEntity, TProperty> AsCheckbox()
        {
            _meta.EditorType = "Checkbox";
            return this;
        }

        /// <summary>渲染为滑动开关（Fluent Switch）</summary>
        public PropertyBuilder<TEntity, TProperty> AsSwitch()
        {
            _meta.EditorType = "Switch";
            return this;
        }

        /// <summary>渲染为数值输入框（Fluent Number）</summary>
        public PropertyBuilder<TEntity, TProperty> AsNumber()
        {
            _meta.EditorType = "Number";
            return this;
        }

        /// <summary>仅日期（yyyy-MM-dd），前端渲染 date 控件。</summary>
        public PropertyBuilder<TEntity, TProperty> AsDate()
        {
            _meta.EditorType = "Date";
            return this;
        }

        /// <summary>日期+时间，前端渲染 datetime-local 控件。</summary>
        public PropertyBuilder<TEntity, TProperty> AsDateTime()
        {
            _meta.EditorType = "DateTime";
            return this;
        }

        /// <summary>仅时间（HH:mm），前端渲染 time 控件。</summary>
        public PropertyBuilder<TEntity, TProperty> AsTime()
        {
            _meta.EditorType = "Time";
            return this;
        }

        /// <summary>密码框，前端渲染 type=password，不明文回显。</summary>
        public PropertyBuilder<TEntity, TProperty> AsPassword()
        {
            _meta.EditorType = "Password";
            return this;
        }

        /// <summary>多行文本域（Fluent TextArea）</summary>
        public PropertyBuilder<TEntity, TProperty> AsMemo(Action<object> config = null)
        {
            _meta.EditorType = "Memo";
            return this;
        }

        /// <summary>单选下拉框（Fluent Select / AclMultiSelect）</summary>
        public PropertyBuilder<TEntity, TProperty> AsDropdown(bool isMultiSelect = false)
        {
            _meta.EditorType = "Dropdown";
            _meta.IsMultiSelect = isMultiSelect;
            var propType = typeof(TProperty);
            var underlying = Nullable.GetUnderlyingType(propType) ?? propType;
            if (underlying.IsEnum)
            {
                _meta.EnumOptions = ACLPlugins.Abstractions.Extensions.EnumHelper.GetOptions(underlying);
            }
            return this;
        }

        /// <summary>
        /// 单选下拉框并指定静态枚举类型
        /// （若属性为 string，自动将枚举名 Key 映射为 value 供前端下拉组件绑定；若为数值枚举则映射为 int 数值）
        /// </summary>
        public PropertyBuilder<TEntity, TProperty> AsDropdown<TEnum>(bool isMultiSelect = false) where TEnum : Enum
        {
            return AsDropdown(typeof(TEnum), isMultiSelect);
        }

        /// <summary>
        /// 单选下拉框并指定静态枚举类型
        /// </summary>
        public PropertyBuilder<TEntity, TProperty> AsDropdown(Type enumType, bool isMultiSelect = false)
        {
            _meta.EditorType = "Dropdown";
            _meta.IsMultiSelect = isMultiSelect;
            if (enumType != null && enumType.IsEnum)
            {
                var options = new List<ACLPlugins.Abstractions.Extensions.EnumOption>();
                bool isStringProp = typeof(TProperty) == typeof(string);
                foreach (Enum value in Enum.GetValues(enumType))
                {
                    options.Add(new ACLPlugins.Abstractions.Extensions.EnumOption
                    {
                        Key = value.ToString(),
                        Value = Convert.ToInt32(value),
                        RawValue = isStringProp ? value.ToString() : Convert.ToInt32(value),
                        Label = value.GetDisplayName()
                    });
                }
                _meta.EnumOptions = options;
            }
            return this;
        }

        /// <summary>单选下拉框并指定静态选项列表</summary>
        public PropertyBuilder<TEntity, TProperty> AsDropdown(IEnumerable<ACLPlugins.Abstractions.Extensions.EnumOption> options, bool isMultiSelect = false)
        {
            _meta.EditorType = "Dropdown";
            _meta.IsMultiSelect = isMultiSelect;
            _meta.EnumOptions = options?.ToList();
            return this;
        }

        /// <summary>多选标签下拉框（Fluent Badge + MultiSelect）</summary>
        public PropertyBuilder<TEntity, TProperty> AsMultiDropdown()
        {
            _meta.EditorType = "Dropdown";
            _meta.IsMultiSelect = true;
            _meta.QueryOperator = QueryOperatorType.In;
            var propType = typeof(TProperty);
            var underlying = Nullable.GetUnderlyingType(propType) ?? propType;
            if (underlying.IsEnum)
            {
                _meta.EnumOptions = ACLPlugins.Abstractions.Extensions.EnumHelper.GetOptions(underlying);
            }
            return this;
        }

        /// <summary>多选标签下拉框并指定静态枚举类型</summary>
        public PropertyBuilder<TEntity, TProperty> AsMultiDropdown<TEnum>() where TEnum : Enum
        {
            return AsMultiDropdown(typeof(TEnum));
        }

        /// <summary>多选标签下拉框并指定静态枚举类型</summary>
        public PropertyBuilder<TEntity, TProperty> AsMultiDropdown(Type enumType)
        {
            _meta.EditorType = "Dropdown";
            _meta.IsMultiSelect = true;
            _meta.QueryOperator = QueryOperatorType.In;
            if (enumType != null && enumType.IsEnum)
            {
                var options = new List<ACLPlugins.Abstractions.Extensions.EnumOption>();
                bool isStringProp = typeof(TProperty) == typeof(string);
                foreach (Enum value in Enum.GetValues(enumType))
                {
                    options.Add(new ACLPlugins.Abstractions.Extensions.EnumOption
                    {
                        Key = value.ToString(),
                        Value = Convert.ToInt32(value),
                        RawValue = isStringProp ? value.ToString() : Convert.ToInt32(value),
                        Label = value.GetDisplayName()
                    });
                }
                _meta.EnumOptions = options;
            }
            return this;
        }

        /// <summary>
        /// 为下拉框注入自定义静态选项集 (value, label)
        /// </summary>
        public PropertyBuilder<TEntity, TProperty> Options(params (string value, string label)[] options)
        {
            _meta.EditorType = "Dropdown";
            if (options != null)
            {
                _meta.EnumOptions = options.Select(o => new ACLPlugins.Abstractions.Extensions.EnumOption
                {
                    Key = o.value,
                    RawValue = o.value,
                    Label = o.label
                }).ToList();
            }
            return this;
        }

        /// <summary>
        /// 为下拉框注入自定义静态选项集
        /// </summary>
        public PropertyBuilder<TEntity, TProperty> Options(IEnumerable<ACLPlugins.Abstractions.Extensions.EnumOption> options)
        {
            _meta.EditorType = "Dropdown";
            _meta.EnumOptions = options?.ToList();
            return this;
        }

        /// <summary>图片展示与上传组件</summary>
        public PropertyBuilder<TEntity, TProperty> AsImage(Action<object> config = null)
        {
            _meta.EditorType = "Image";
            return this;
        }

        // =========================================================================
        // 2. 🔍 查询检索与过滤 (Search... 系列)
        // =========================================================================

        /// <summary>模糊搜索（SQL: LIKE '%val%'）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchLike() { _meta.QueryOperator = QueryOperatorType.Like; return this; }

        /// <summary>集合包含搜索（SQL: IN (...)）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchIn() { _meta.QueryOperator = QueryOperatorType.In; return this; }

        /// <summary>前缀匹配搜索（SQL: LIKE 'val%'）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchStartsWith() { _meta.QueryOperator = QueryOperatorType.StartsWith; return this; }

        /// <summary>后缀匹配搜索（SQL: LIKE '%val'）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchEndsWith() { _meta.QueryOperator = QueryOperatorType.EndsWith; return this; }

        /// <summary>大于搜索（SQL: > val）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchGreaterThan() { _meta.QueryOperator = QueryOperatorType.GreaterThan; return this; }

        /// <summary>大于等于搜索（SQL: >= val）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchGreaterThanOrEqual() { _meta.QueryOperator = QueryOperatorType.GreaterThanOrEqual; return this; }

        /// <summary>小于搜索（SQL: < val）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchLessThan() { _meta.QueryOperator = QueryOperatorType.LessThan; return this; }

        /// <summary>小于等于搜索（SQL: <= val）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchLessThanOrEqual() { _meta.QueryOperator = QueryOperatorType.LessThanOrEqual; return this; }

        /// <summary>不等于搜索（SQL: != val）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchNotEqual() { _meta.QueryOperator = QueryOperatorType.NotEqual; return this; }

        /// <summary>日期范围区间搜索（SQL: >= start AND <= end，前端渲染 [开始] 至 [结束] 两个框）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchDateRange() { _meta.EditorType = "DateRange"; return this; }
        /// <summary>日期范围区间搜索（别名）</summary>
        public PropertyBuilder<TEntity, TProperty> AsDateRange() => SearchDateRange();
        /// <summary>日期时间范围区间搜索（含时分秒，SQL: >= start AND <= end）</summary>
        public PropertyBuilder<TEntity, TProperty> SearchDateTimeRange() { _meta.EditorType = "DateTimeRange"; return this; }
        /// <summary>日期时间范围区间搜索（含时分秒，别名）</summary>
        public PropertyBuilder<TEntity, TProperty> AsDateTimeRange() => SearchDateTimeRange();

        public PropertyBuilder<TEntity, TProperty> EnableSearchOnEnter(bool enable = true)
        {
            _meta.SearchOnEnter = enable;
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> EnableAutoComplete(string value = "on")
        {
            _meta.AutoComplete = value;
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> DisableAutoComplete()
        {
            _meta.AutoComplete = "off";
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> AlignLeft()
        {
            _meta.Align = "left";
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> AlignCenter()
        {
            _meta.Align = "center";
            return this;
        }

        public PropertyBuilder<TEntity, TProperty> AlignRight()
        {
            _meta.Align = "right";
            return this;
        }

        // =========================================================================
        // 3. 🔌 字段数据源 / 默认值 / 选型 (From... / For...)
        // =========================================================================

        /// <summary>
        /// 声明上游依赖字段：上游为空时本字段不可选；上游变更时本字段（及其回填字段）被清空。
        /// </summary>
        public PropertyBuilder<TEntity, TProperty> DependsOn<TVal>(Expression<Func<TEntity, TVal>> upstream)
        {
            var name = GetMemberName(upstream);
            if (string.IsNullOrEmpty(name)) return this;

            _meta.DependsOn ??= new List<string>();
            if (!_meta.DependsOn.Contains(name)) _meta.DependsOn.Add(name);
            return this;
        }

        /// <summary>用插件自己的 Vue 单元格按行数据渲染。</summary>
        public PropertyBuilder<TEntity, TProperty> UseCell(string componentUrl)
        {
            if (string.IsNullOrWhiteSpace(componentUrl))
                throw new ArgumentException("单元格组件地址不能为空。", nameof(componentUrl));
            _meta.CellComponent = componentUrl;
            return this;
        }

        /// <summary>
        /// 把该列渲染成超链接，点击跳到 <paramref name="urlTemplate"/>。
        /// 模板用 <c>{字段名}</c> 取当前行的值，例如 <c>AsLink("/workflow/trace/{Id}")</c>。
        /// </summary>
        /// <param name="urlTemplate">目标地址模板，字段占位写 <c>{PropertyName}</c>。</param>
        /// <param name="title">页签标题模板，占位写法同上；留空则用列标签加单元格值。</param>
        /// <param name="target">打开方式，默认在宿主页签内打开。</param>
        public PropertyBuilder<TEntity, TProperty> AsLink(
            string urlTemplate,
            string? title = null,
            LinkTarget target = LinkTarget.Tab)
        {
            if (string.IsNullOrWhiteSpace(urlTemplate))
                throw new ArgumentException("链接地址模板不能为空。", nameof(urlTemplate));

            _meta.LinkUrlTemplate = urlTemplate.Trim();
            _meta.LinkTitleTemplate = string.IsNullOrWhiteSpace(title) ? null : title!.Trim();
            _meta.LinkTarget = target.ToString().ToLowerInvariant();
            return this;
        }

        /// <summary>
        /// 本字段值变更前弹出确认框。常用于切换供应商等会清空下游选型的场景。
        /// </summary>
        public PropertyBuilder<TEntity, TProperty> ConfirmOnChange(string message)
        {
            if (!string.IsNullOrWhiteSpace(message))
                _meta.ConfirmOnChange = message;
            return this;
        }

        /// <summary>新建时的初始值。</summary>
        public PropertyBuilder<TEntity, TProperty> DefaultValue(TProperty value)
        {
            _meta.DefaultValue = NormalizeDefaultValue(value);
            _meta.HasDefaultValue = true;
            return this;
        }

        /// <summary>新建时的动态初始值（如 <see cref="DefaultValues.Today"/>）。</summary>
        public PropertyBuilder<TEntity, TProperty> DefaultValue(DefaultValueToken token)
        {
            _meta.DefaultValue = token?.Token;
            _meta.HasDefaultValue = true;
            return this;
        }

        private static object? NormalizeDefaultValue(object? value)
        {
            switch (value)
            {
                case null:
                    return null;
                case DefaultValueToken token:
                    return token.Token;
                case Enum e:
                    return Convert.ToInt32(e);
                case DateTime dt:
                    return dt.TimeOfDay == TimeSpan.Zero
                        ? dt.ToString("yyyy-MM-dd")
                        : dt.ToString("yyyy-MM-dd HH:mm:ss");
                default:
                    return value;
            }
        }

        private static string GetMemberName<T, TVal>(Expression<Func<T, TVal>> expression)
        {
            if (expression.Body is MemberExpression member) return member.Member.Name;
            if (expression.Body is UnaryExpression unary && unary.Operand is MemberExpression inner) return inner.Member.Name;
            throw new ArgumentException("表达式必须是属性访问，如 p => p.SupplierId。", nameof(expression));
        }
    }

    public class ChildPropertyBuilder<TEntity, TProperty>
    {
        private readonly EntityChildMeta _meta;

        public ChildPropertyBuilder(EntityChildMeta meta)
        {
            _meta = meta;
        }

        public ChildPropertyBuilder<TEntity, TProperty> Label(string label)
        {
            _meta.Label = label;
            return this;
        }

        public ChildPropertyBuilder<TEntity, TProperty> Header(string label) => Label(label);

        /// <summary>随父保存的子表只留在列表页布局，不进新增/编辑弹窗。</summary>
        public ChildPropertyBuilder<TEntity, TProperty> HideInDialog()
        {
            _meta.HideInDialog = true;
            return this;
        }

        /// <summary>子表使用指定 ViewCode 的 PageView（数据仍属子实体）。</summary>
        public ChildPropertyBuilder<TEntity, TProperty> UseViewCode(string viewCode)
        {
            if (string.IsNullOrWhiteSpace(viewCode))
                throw new ArgumentException("ViewCode 不能为空。", nameof(viewCode));
            _meta.ViewCode = viewCode.Trim();
            return this;
        }

        /// <summary>子表使用指定 PageView 类型解析出的 ViewCode。</summary>
        public ChildPropertyBuilder<TEntity, TProperty> UseView<TView>() where TView : class, new()
        {
            _meta.ViewCode = PageViewLocator.ResolveViewCode<TView>();
            return this;
        }
    }

    /// <summary>
    /// 附加子表：列表页下方的关系页签，由子实体自己的页面维护。
    /// 复用 <see cref="ChildPropertyBuilder{TEntity,TProperty}"/> 的 Header/View 配置；故意不暴露 <c>HideInDialog</c>（附加子表永不进弹窗）。
    /// </summary>
    public class AttachedChildBuilder<TEntity, TChild>
    {
        private readonly ChildPropertyBuilder<TEntity, TChild> _inner;

        public AttachedChildBuilder(EntityChildMeta meta)
        {
            _inner = new ChildPropertyBuilder<TEntity, TChild>(meta);
        }

        public AttachedChildBuilder<TEntity, TChild> Header(string label)
        {
            _inner.Header(label);
            return this;
        }

        public AttachedChildBuilder<TEntity, TChild> UseViewCode(string viewCode)
        {
            _inner.UseViewCode(viewCode);
            return this;
        }

        public AttachedChildBuilder<TEntity, TChild> UseView<TView>() where TView : class, new()
        {
            _inner.UseView<TView>();
            return this;
        }
    }

    /// <summary>
    /// 页面布局声明器：用 Row/Column 组合任意内容槽（主表、子表、自定义 Panel…）。
    /// 容器节点与内容节点分离，不覆盖 Kind。
    /// </summary>
    public sealed class PageLayoutBuilder<TEntity>
    {
        private readonly LayoutNodeMeta _root = new() { Kind = nameof(LayoutNodeKind.Stack) };

        public PageLayoutBuilder<TEntity> Row(string size, Action<PageLayoutCellBuilder<TEntity>>? configure = null)
        {
            if (configure == null && IsAutoSize(size))
            {
                _root.Nodes.Add(new LayoutNodeMeta
                {
                    Kind = nameof(LayoutNodeKind.Splitter),
                    Size = size
                });
                return this;
            }

            var row = new LayoutNodeMeta
            {
                Kind = nameof(LayoutNodeKind.Row),
                Size = size
            };
            configure?.Invoke(new PageLayoutCellBuilder<TEntity>(row));
            _root.Nodes.Add(row);
            return this;
        }

        internal LayoutNodeMeta Build(EntityViewMeta meta)
        {
            ValidateChildRefs(_root, meta);
            return _root;
        }

        private static bool IsAutoSize(string size)
            => string.Equals(size?.Trim(), "Auto", StringComparison.OrdinalIgnoreCase);

        private static void ValidateChildRefs(LayoutNodeMeta node, EntityViewMeta meta)
        {
            if (string.Equals(node.Kind, nameof(LayoutNodeKind.Content), StringComparison.OrdinalIgnoreCase)
                && (string.Equals(node.Content, nameof(LayoutContentKind.Child), StringComparison.OrdinalIgnoreCase)
                    || string.Equals(node.Content, nameof(LayoutContentKind.ChildrenOf), StringComparison.OrdinalIgnoreCase)))
            {
                if (string.IsNullOrWhiteSpace(node.ChildProperty))
                    throw new InvalidOperationException("Layout 的 Child/ChildrenOf 必须关联子属性名。");

                if (meta.Children.All(c => !string.Equals(c.PropertyName, node.ChildProperty, StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException(
                        $"Layout 引用了子表 {node.ChildProperty}，但尚未 BindChildProperty 或 AttachChild。" +
                        "请在 OnGlobal 中先声明子表，再声明 Layout。");
                }
            }

            foreach (var child in node.Nodes)
                ValidateChildRefs(child, meta);
        }
    }

    /// <summary>单行/单列内容构建器。</summary>
    public sealed class PageLayoutCellBuilder<TEntity>
    {
        private readonly LayoutNodeMeta _node;
        private bool _tabs;

        internal PageLayoutCellBuilder(LayoutNodeMeta node) => _node = node;

        /// <summary>多子以 Tabs 呈现（在多次 Child 之前调用）。</summary>
        public PageLayoutCellBuilder<TEntity> AsTabs()
        {
            _tabs = true;
            _node.Presentation = "Tabs";
            return this;
        }

        /// <summary>
        /// 横排一列。无 configure 且 size 为 Auto 时，表示列间可拖分割条（对称于 <c>.Row("Auto")</c>）。
        /// 未写 <c>.Column("Auto")</c> 则不可左右拖，仅按 Size 比例排布。
        /// </summary>
        public PageLayoutCellBuilder<TEntity> Column(string size, Action<PageLayoutCellBuilder<TEntity>>? configure = null)
        {
            var group = _node.Nodes.FirstOrDefault(n =>
                string.Equals(n.Kind, nameof(LayoutNodeKind.ColumnGroup), StringComparison.OrdinalIgnoreCase));
            if (group == null)
            {
                group = new LayoutNodeMeta { Kind = nameof(LayoutNodeKind.ColumnGroup) };
                _node.Nodes.Add(group);
            }

            if (configure == null && IsAutoSize(size))
            {
                group.Nodes.Add(new LayoutNodeMeta
                {
                    Kind = nameof(LayoutNodeKind.Splitter),
                    Size = size
                });
                return this;
            }

            var col = new LayoutNodeMeta
            {
                Kind = nameof(LayoutNodeKind.Column),
                Size = size
            };
            configure?.Invoke(new PageLayoutCellBuilder<TEntity>(col));
            group.Nodes.Add(col);
            return this;
        }

        private static bool IsAutoSize(string size)
            => string.Equals(size?.Trim(), "Auto", StringComparison.OrdinalIgnoreCase);

        public void Master()
        {
            _node.Nodes.Add(new LayoutNodeMeta
            {
                Kind = nameof(LayoutNodeKind.Content),
                Content = nameof(LayoutContentKind.Master)
            });
        }

        /// <summary>渲染已 BindChildProperty 或 AttachChild 的子表。</summary>
        public PageLayoutCellBuilder<TEntity> Child<TChildEntity>(
            Expression<Func<TEntity, IEnumerable<TChildEntity>>> childListExpr)
            => ChildCore(GetMemberName(childListExpr), null, null, null);

        /// <summary>按名字渲染附加子表（无实体列表属性时用）。</summary>
        public PageLayoutCellBuilder<TEntity> Child(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("子表名不能为空。", nameof(name));
            return ChildCore(name.Trim(), null, null, null);
        }

        /// <summary>
        /// 渲染已 BindChildProperty 的子表，并按等值过滤行（如 CheckKind）。
        /// Value 写 OData 字面量：枚举用数字，字符串加单引号。
        /// </summary>
        public PageLayoutCellBuilder<TEntity> Child<TChildEntity>(
            Expression<Func<TEntity, IEnumerable<TChildEntity>>> childListExpr,
            string filterField,
            string filterValue,
            string? title = null)
            => ChildCore(GetMemberName(childListExpr), filterField, filterValue, title);

        private PageLayoutCellBuilder<TEntity> ChildCore(
            string childName,
            string? filterField,
            string? filterValue,
            string? title)
        {
            var content = new LayoutNodeMeta
            {
                Kind = nameof(LayoutNodeKind.Content),
                Content = nameof(LayoutContentKind.Child),
                ChildProperty = childName,
                Title = title
            };
            if (!string.IsNullOrWhiteSpace(filterField))
            {
                content.ChildFilter = new LayoutChildFilter
                {
                    Field = filterField.Trim(),
                    Value = filterValue ?? ""
                };
            }
            if (_tabs || string.Equals(_node.Presentation, "Tabs", StringComparison.OrdinalIgnoreCase))
                _node.Presentation = "Tabs";
            _node.Nodes.Add(content);
            return this;
        }

        /// <summary>
        /// 跟随子表选中行，渲染其子实体上<strong>指定</strong>的下级列表。
        /// <code>.ChildrenOf(p => p.PageViews, pv => pv.Buttons)</code>
        /// </summary>
        public PageLayoutCellBuilder<TEntity> ChildrenOf<TChildEntity, TGrandProp>(
            Expression<Func<TEntity, IEnumerable<TChildEntity>>> childListExpr,
            Expression<Func<TChildEntity, TGrandProp>> grandchildExpr)
        {
            _node.Nodes.Add(new LayoutNodeMeta
            {
                Kind = nameof(LayoutNodeKind.Content),
                Content = nameof(LayoutContentKind.ChildrenOf),
                ChildProperty = GetMemberName(childListExpr),
                GrandchildProperty = GetMemberName(grandchildExpr)
            });
            return this;
        }

        /// <summary>跟随子表选中行，渲染其子实体上全部下级（多个时 Tabs）。</summary>
        public PageLayoutCellBuilder<TEntity> ChildrenOf<TChildEntity>(
            Expression<Func<TEntity, IEnumerable<TChildEntity>>> childListExpr)
        {
            _node.Nodes.Add(new LayoutNodeMeta
            {
                Kind = nameof(LayoutNodeKind.Content),
                Content = nameof(LayoutContentKind.ChildrenOf),
                ChildProperty = GetMemberName(childListExpr)
            });
            return this;
        }

        /// <summary>
        /// 声明自定义面板槽，在当前格子挂载不绑定实体子表的 Vue 组件（接收 entityName、selection、panelKey、title 等 props）。
        /// </summary>
        public PageLayoutCellBuilder<TEntity> Panel(string scriptUrl, string? title = null, string? key = null)
        {
            if (string.IsNullOrWhiteSpace(scriptUrl))
                throw new ArgumentException("Panel 必须指定 ScriptUrl。", nameof(scriptUrl));

            _node.Nodes.Add(new LayoutNodeMeta
            {
                Kind = nameof(LayoutNodeKind.Content),
                Content = nameof(LayoutContentKind.Panel),
                PanelKey = key,
                ScriptUrl = scriptUrl.Trim(),
                Title = title
            });
            return this;
        }

        /// <summary>嵌入另一张 ContentView。绑定字段是宿主行上的 recordId；空/0 不挂载。</summary>
        public PageLayoutCellBuilder<TEntity> Part<TView>(
            Expression<Func<TEntity, object?>> bind,
            Action<PartContextBuilder<TEntity>>? configure = null)
            where TView : class, IContentView, new()
        {
            var bindField = GetMemberName(bind);
            var viewCode = ResolvePartViewCode<TView>();
            var pass = new List<string>();
            if (configure != null)
            {
                var ctx = new PartContextBuilder<TEntity>(pass);
                configure(ctx);
            }

            ApplyTabsPresentation();
            _node.Nodes.Add(new LayoutNodeMeta
            {
                Kind = nameof(LayoutNodeKind.Content),
                Content = nameof(LayoutContentKind.Part),
                ViewCode = viewCode,
                BindField = bindField,
                PassFields = pass,
                Title = ResolvePartTitle<TView>()
            });
            return this;
        }

        /// <summary>
        /// 合并其它插件对当前宿主实体贡献的 Part。
        /// 写在 <c>AsTabs()</c> 之后；无贡献者时为空操作。
        /// </summary>
        public PageLayoutCellBuilder<TEntity> ContributedParts(string? slot = null)
        {
            var hostName = typeof(TEntity).Name;
            var slotName = string.IsNullOrWhiteSpace(slot) ? "default" : slot.Trim();
            var sp = AppServices.Current;
            if (sp == null)
                return this;

            IEnumerable<IEntityPagePartContributor> contributors;
            try
            {
                contributors = sp.GetServices<IEntityPagePartContributor>();
            }
            catch
            {
                return this;
            }

            foreach (var part in contributors
                .SelectMany(c => c.GetContributions() ?? Enumerable.Empty<EntityPagePartContribution>())
                .Where(p => p != null
                    && string.Equals(p.HostEntityName, hostName, StringComparison.Ordinal)
                    && string.Equals(
                        string.IsNullOrWhiteSpace(p.Slot) ? "default" : p.Slot.Trim(),
                        slotName,
                        StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(p.ViewCode))
                .OrderBy(p => p.Order)
                .ThenBy(p => p.Title, StringComparer.Ordinal))
            {
                ApplyTabsPresentation();
                _node.Nodes.Add(new LayoutNodeMeta
                {
                    Kind = nameof(LayoutNodeKind.Content),
                    Content = nameof(LayoutContentKind.Part),
                    ViewCode = part.ViewCode.Trim(),
                    BindField = string.IsNullOrWhiteSpace(part.BindField) ? "Id" : part.BindField.Trim(),
                    Title = part.Title
                });
            }

            return this;
        }

        private void ApplyTabsPresentation()
        {
            if (_tabs || string.Equals(_node.Presentation, "Tabs", StringComparison.OrdinalIgnoreCase))
                _node.Presentation = "Tabs";
        }

        private static string ResolvePartViewCode<TView>() where TView : class, IContentView, new()
            => PageViewLocator.ResolveViewCode<TView>();

        private static string? ResolvePartTitle<TView>() where TView : class, IContentView, new()
        {
            try
            {
                var meta = PageViewLocator.BuildMeta(new TView());
                return string.IsNullOrWhiteSpace(meta?.DomainName) ? null : meta.DomainName;
            }
            catch
            {
                return null;
            }
        }

        internal static string PeekMemberName<T, TProp>(Expression<Func<T, TProp>> expression)
            => GetMemberName(expression);

        private static string GetMemberName<T, TProp>(Expression<Func<T, TProp>> expression)
        {
            if (expression.Body is MemberExpression member)
                return member.Member.Name;
            if (expression.Body is UnaryExpression unary && unary.Operand is MemberExpression inner)
                return inner.Member.Name;
            throw new ArgumentException("Expression is not a member access", nameof(expression));
        }
    }

    public sealed class ViewRouteKeyBuilder
    {
        private readonly ViewRouteKeyMeta _meta;
        internal ViewRouteKeyBuilder(ViewRouteKeyMeta meta) => _meta = meta;

        /// <summary>从来源行再带一列到 URL context。</summary>
        public ViewRouteKeyBuilder Pass(string sourceProperty)
        {
            if (!string.IsNullOrWhiteSpace(sourceProperty)
                && !_meta.Pass.Contains(sourceProperty, StringComparer.OrdinalIgnoreCase))
            {
                _meta.Pass.Add(sourceProperty.Trim());
            }
            return this;
        }
    }

    public sealed class PartContextBuilder<TEntity>
    {
        private readonly List<string> _fields;
        internal PartContextBuilder(List<string> fields) => _fields = fields;

        public PartContextBuilder<TEntity> Pass(Expression<Func<TEntity, object?>> field)
        {
            var name = PageLayoutCellBuilder<TEntity>.PeekMemberName(field);
            if (!string.IsNullOrWhiteSpace(name)
                && !_fields.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                _fields.Add(name);
            }
            return this;
        }
    }

    public class CommandBuilder
    {
        private readonly EntityCommandMeta _meta;

        public CommandBuilder(EntityCommandMeta meta)
        {
            _meta = meta;
        }

        internal EntityCommandMeta Metadata => _meta;

        public CommandBuilder BindDataSource<TSource>() where TSource : ACLPlugins.UI.Definition.DataSources.FieldDataSource
            => BindDataSource(typeof(TSource).GetCustomAttribute<ACLPlugins.UI.Definition.DataSources.DataSourceAttribute>(false)?.Key
                ?? throw new InvalidOperationException("Data source identity is required."));
        public CommandBuilder BindDataSource(string sourceKey)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
            _meta.Selection = new() { SourceKey = sourceKey, Presentation = "Lookup", Multiple = true, Storage = "array" };
            return this;
        }

        public CommandBuilder HasIcon(string icon)
        {
            _meta.Icon = icon;
            return this;
        }

        public CommandBuilder WithAppearance(string appearance)
        {
            _meta.Appearance = appearance;
            return this;
        }

        public CommandBuilder WithCommandJs(string scriptUrl)
        {
            _meta.ScriptUrl = scriptUrl;
            return this;
        }

        public CommandBuilder WithPermission(string permissionCode)
        {
            _meta.PermissionCode = permissionCode;
            return this;
        }

        public CommandBuilder RequireParent(bool require = true)
        {
            _meta.RequireParent = require;
            return this;
        }

        /// <summary>
        /// 配置命令说明文本（用于角色权限分配时的卡片副标题说明）
        /// </summary>
        public CommandBuilder WithDescription(string description)
        {
            _meta.Description = description;
            return this;
        }

        /// <summary>放进已声明的按钮分组，工具栏显示为该分组的下拉项。</summary>
        public CommandBuilder InGroup(string groupCode)
        {
            if (string.IsNullOrWhiteSpace(groupCode))
                throw new ArgumentException("按钮分组编码不能为空。", nameof(groupCode));
            _meta.Group = groupCode.Trim();
            return this;
        }
    }

    public sealed class CommandPermissionGroup
    {
        private readonly CommandBuilder[] _commands;
        internal CommandPermissionGroup(CommandBuilder[] commands) => _commands = commands;

    }

    /// <summary>表单逻辑分组高级配置项</summary>
    public class ViewGroupConfig
    {
        private readonly ViewGroupMeta _meta;

        public ViewGroupConfig(ViewGroupMeta meta)
        {
            _meta = meta;
        }

        public ViewGroupConfig Style(GroupStyle style)
        {
            _meta.Style = style;
            return this;
        }

        public ViewGroupConfig Columns(int columns)
        {
            _meta.FormColumns = columns;
            return this;
        }

        public ViewGroupConfig ColumnDefinitions(params string[] columnDefs)
        {
            if (columnDefs != null && columnDefs.Length > 0)
            {
                _meta.ColumnDefinitions = GridColumnDefinitionNormalizer.ToCssGridTemplate(columnDefs);
                _meta.FormColumns = columnDefs.Length;
            }
            return this;
        }

        public ViewGroupConfig Collapsible(bool defaultCollapsed = false)
        {
            _meta.Collapsible = true;
            _meta.DefaultCollapsed = defaultCollapsed;
            return this;
        }

        public ViewGroupConfig Description(string description)
        {
            _meta.Description = description;
            return this;
        }

        public ViewGroupConfig CustomClass(string cssClass)
        {
            _meta.CustomClass = cssClass;
            return this;
        }

        public ViewGroupConfig CustomStyle(string inlineStyle)
        {
            _meta.CustomStyle = inlineStyle;
            return this;
        }
    }

    /// <summary>表单逻辑分组构建器，支持在该分组内集中配置字段并自动注入分组元数据</summary>
    public class ViewGroupBuilder<TEntity>
    {
        private readonly ViewBuilder<TEntity> _viewBuilder;
        private readonly ViewGroupMeta _meta;

        public ViewGroupBuilder(ViewBuilder<TEntity> viewBuilder, ViewGroupMeta meta)
        {
            _viewBuilder = viewBuilder;
            _meta = meta;
        }

        public ViewGroupMeta Meta => _meta;

        public ViewGroupBuilder<TEntity> Style(GroupStyle style)
        {
            _meta.Style = style;
            return this;
        }

        public ViewGroupBuilder<TEntity> Columns(int columns)
        {
            _meta.FormColumns = columns;
            return this;
        }

        public ViewGroupBuilder<TEntity> ColumnDefinitions(params string[] columnDefs)
        {
            if (columnDefs != null && columnDefs.Length > 0)
            {
                _meta.ColumnDefinitions = GridColumnDefinitionNormalizer.ToCssGridTemplate(columnDefs);
                _meta.FormColumns = columnDefs.Length;
            }
            return this;
        }

        public ViewGroupBuilder<TEntity> Collapsible(bool defaultCollapsed = false)
        {
            _meta.Collapsible = true;
            _meta.DefaultCollapsed = defaultCollapsed;
            return this;
        }

        public ViewGroupBuilder<TEntity> Description(string description)
        {
            _meta.Description = description;
            return this;
        }

        public ViewGroupBuilder<TEntity> CustomClass(string cssClass)
        {
            _meta.CustomClass = cssClass;
            return this;
        }

        public ViewGroupBuilder<TEntity> CustomStyle(string inlineStyle)
        {
            _meta.CustomStyle = inlineStyle;
            return this;
        }

        /// <summary>绑定属性并自动归入当前分组</summary>
        public PropertyBuilder<TEntity, TProperty> BindProperty<TProperty>(Expression<Func<TEntity, TProperty>> expression)
        {
            var builder = _viewBuilder.BindProperty(expression);
            builder.Meta.Group = _meta.Name;
            builder.Meta.GroupStyle = _meta.Style.ToString();
            return builder;
        }

        /// <summary>绑定属性并自动归入当前分组</summary>
        public PropertyBuilder<TEntity, TProperty> BindProperty<TProperty>(IViewProperty<TProperty> property)
        {
            var builder = _viewBuilder.BindProperty(property);
            builder.Meta.Group = _meta.Name;
            builder.Meta.GroupStyle = _meta.Style.ToString();
            return builder;
        }
    }

    public class ViewBuilder<TEntity>
    {
        public EntityViewMeta Meta { get; } = new EntityViewMeta { EntityName = typeof(TEntity).Name };
        /// <summary>拥有页面 View 权限即获得此 Lookup 查询权限（包括候选和回显）；数据行范围仍独立检查。</summary>

        
        private string _viewContext = "Global";
        private ViewGroupMeta? _activeGroup;
        internal bool CustomToolbarConfigured { get; private set; } = false;

        internal void SetContext(string context)
        {
            _viewContext = context;
        }

        public void DomainName(string name)
        {
            Meta.DomainName = name;
        }

        /// <summary>页名。不写则等于实体名。</summary>
        public void ViewCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return;
            Meta.ViewCode = code.Trim();
            Meta.ViewCodeIsExplicit = true;
        }

        /// <summary>
        /// 静默页：不进侧栏、不查自己的进页权（跟宿主）；工具栏按钮仍查权限。
        /// 不是 Layout Part，也不是表单/记录页。
        /// </summary>
        public void Silent() => Meta.IsPart = true;

        /// <summary>同 <see cref="Silent"/>（旧名）。</summary>
        [Obsolete("改用 Silent()。")]
        public void EmbeddedOnly() => Silent();

        /// <summary>同 <see cref="Silent"/>（旧名）。</summary>
        [Obsolete("改用 Silent()。")]
        public void AsPart() => Silent();

        /// <summary>认领打开规则。id 表达式只取属性名，读的是来源行。</summary>
        public ViewRouteKeyBuilder RouteKey<TId>(string scope, int key, Expression<Func<TEntity, TId>> idFrom)
            => RouteKey(scope, key, GetMemberName(idFrom));

        /// <summary>认领打开规则。id 属性名来自来源行（本页 T 上可以没有该列）。</summary>
        public ViewRouteKeyBuilder RouteKey(string scope, int key, string idProperty)
        {
            if (string.IsNullOrWhiteSpace(scope)) throw new ArgumentException("RouteKey 必须指定 scope。", nameof(scope));
            if (string.IsNullOrWhiteSpace(idProperty)) throw new ArgumentException("RouteKey 必须指定来源行 id 属性名。", nameof(idProperty));

            var route = new ViewRouteKeyMeta
            {
                Scope = scope.Trim(),
                Key = key,
                IdProperty = idProperty.Trim()
            };
            Meta.RouteKeys.Add(route);
            return new ViewRouteKeyBuilder(route);
        }

        private static string GetMemberName<T, TProp>(Expression<Func<T, TProp>> expression)
        {
            if (expression.Body is MemberExpression member)
                return member.Member.Name;
            if (expression.Body is UnaryExpression unary && unary.Operand is MemberExpression inner)
                return inner.Member.Name;
            throw new ArgumentException("Expression is not a member access", nameof(expression));
        }

        public void SetFormColumns(int columns)
        {
            Meta.FormColumns = columns;
        }

        public void SetDialogWidth(string width)
        {
            Meta.DialogWidth = width;
        }

        public void SetDialogHeight(string height)
        {
            Meta.DialogHeight = height;
        }

        /// <summary>设置整页默认表单分组展示风格</summary>
        public void DefaultGroupStyle(GroupStyle style)
        {
            Meta.DefaultGroupStyle = style;
        }

        /// <summary>获取或新增逻辑分组配置元数据</summary>
        public ViewGroupMeta GetOrCreateGroupMeta(string name, GroupStyle? style = null)
        {
            var group = Meta.Groups.FirstOrDefault(g => g.Name == name);
            if (group == null)
            {
                group = new ViewGroupMeta
                {
                    Name = name,
                    Style = style ?? Meta.DefaultGroupStyle
                };
                Meta.Groups.Add(group);
            }
            else if (style.HasValue)
            {
                group.Style = style.Value;
            }
            return group;
        }

        /// <summary>分组包裹语法块（使用默认风格或整页默认风格）</summary>
        public ViewBuilder<TEntity> Group(string name, Action<ViewGroupBuilder<TEntity>> configure)
        {
            return Group(name, Meta.DefaultGroupStyle, configure);
        }

        /// <summary>分组包裹语法块（指定风格：GroupBox/FieldSet、Card、Line、Divider、Plain）</summary>
        public ViewBuilder<TEntity> Group(string name, GroupStyle style, Action<ViewGroupBuilder<TEntity>> configure)
        {
            var groupMeta = GetOrCreateGroupMeta(name, style);
            var prevGroup = _activeGroup;
            _activeGroup = groupMeta;
            try
            {
                var groupBuilder = new ViewGroupBuilder<TEntity>(this, groupMeta);
                configure(groupBuilder);
            }
            finally
            {
                _activeGroup = prevGroup;
            }
            return this;
        }

        /// <summary>分组包裹语法块（指定风格与是否可折叠）</summary>
        public ViewBuilder<TEntity> Group(string name, GroupStyle style, bool isCollapsible, Action<ViewGroupBuilder<TEntity>> configure, bool defaultCollapsed = false)
        {
            var groupMeta = GetOrCreateGroupMeta(name, style);
            groupMeta.Collapsible = isCollapsible;
            groupMeta.DefaultCollapsed = defaultCollapsed;
            var prevGroup = _activeGroup;
            _activeGroup = groupMeta;
            try
            {
                var groupBuilder = new ViewGroupBuilder<TEntity>(this, groupMeta);
                configure(groupBuilder);
            }
            finally
            {
                _activeGroup = prevGroup;
            }
            return this;
        }

        /// <summary>分组包裹语法块（高级配置委托，如列数、可折叠、自定义样式）</summary>
        public ViewBuilder<TEntity> Group(string name, Action<ViewGroupConfig> groupConfig, Action<ViewGroupBuilder<TEntity>> configure)
        {
            var groupMeta = GetOrCreateGroupMeta(name);
            groupConfig(new ViewGroupConfig(groupMeta));
            var prevGroup = _activeGroup;
            _activeGroup = groupMeta;
            try
            {
                var groupBuilder = new ViewGroupBuilder<TEntity>(this, groupMeta);
                configure(groupBuilder);
            }
            finally
            {
                _activeGroup = prevGroup;
            }
            return this;
        }

        /// <summary>经典 using 作用域语法声明分组（离开 using 块后自动恢复默认上下文）</summary>
        public IDisposable DeclareGroup(string name, GroupStyle? style = null, bool collapsible = false, int? columns = null, bool defaultCollapsed = false)
        {
            var groupMeta = GetOrCreateGroupMeta(name, style);
            if (collapsible) groupMeta.Collapsible = true;
            if (defaultCollapsed) groupMeta.DefaultCollapsed = true;
            if (columns.HasValue) groupMeta.FormColumns = columns.Value;

            var prevGroup = _activeGroup;
            _activeGroup = groupMeta;
            return new GroupScope(() => _activeGroup = prevGroup);
        }

        private sealed class GroupScope : IDisposable
        {
            private readonly Action _onDispose;
            private bool _disposed;
            public GroupScope(Action onDispose) => _onDispose = onDispose;
            public void Dispose()
            {
                if (!_disposed)
                {
                    _disposed = true;
                    _onDispose();
                }
            }
        }

        /// <summary>
        /// 设置列表数据行高度（像素）。未调用时前端使用标准行高 24。
        /// </summary>
        public void SetListRowHeight(int heightPx)
        {
            if (heightPx <= 0) return;
            Meta.ListRowHeight = heightPx;
        }

        /// <summary>追加列表行条件样式（旧版字符串表达式，请改用扩展方法 Lambda  overload）。</summary>
        [Obsolete("请改用 ViewBuilder.AddRowStyleRule(Expression<Func<TEntity,bool>>, ...)。", false)]
        public void AddRowStyleRule(string expression, string style, string? cssClass = null)
        {
            Extensions.ViewRowStyleRuleExtensions.AddRowStyleRuleLegacy(this, expression, style, cssClass);
        }

        /// <summary>
        /// 定义网格列宽，对应前端 CSS <c>grid-template-columns</c>。
        /// 在 OnQuery() 中调用时定义查询栏栅格排版，在 OnDetails()/OnGlobal() 中调用时定义详情表单排版。
        /// 请直接写 CSS 值，例如 <c>"1fr"</c>、<c>"2fr"</c>、<c>"160px"</c>、<c>"minmax(100px,1fr)"</c>。
        /// </summary>
        public void ColumnDefinitions(params string[] columnWidths)
        {
            if (columnWidths != null && columnWidths.Length > 0)
            {
                var css = GridColumnDefinitionNormalizer.ToCssGridTemplate(columnWidths);
                if (_viewContext == "Query")
                {
                    Meta.QueryColumnDefinitions = css;
                }
                else
                {
                    Meta.ColumnDefinitions = css;
                    Meta.FormColumns = columnWidths.Length;
                }
            }
        }

        /// <summary>
        /// 定义网格列宽（像素数值，如 100, 200 → <c>100px 200px</c>）。
        /// 在 OnQuery() 中调用时定义查询栏栅格排版，在 OnDetails()/OnGlobal() 中调用时定义详情表单排版。
        /// </summary>
        public void ColumnDefinitions(params int[] pixelWidths)
        {
            if (pixelWidths != null && pixelWidths.Length > 0)
            {
                var css = string.Join(" ", pixelWidths.Select(w => $"{w}px"));
                if (_viewContext == "Query")
                {
                    Meta.QueryColumnDefinitions = css;
                }
                else
                {
                    Meta.ColumnDefinitions = css;
                    Meta.FormColumns = pixelWidths.Length;
                }
            }
        }

        /// <summary>
        /// 开启/关闭列表视图中的默认审计轨迹字段（创建人、创建时间、修改人、修改时间）
        /// </summary>
        public void ShowAuditProperties(bool show = true)
        {
            Meta.ShowAuditProperties = show;
        }

        internal void AppendAuditPropertiesAtEnd()
        {
            var oldContext = _viewContext;
            _viewContext = "List";
            try
            {
                var auditNames = new System.Collections.Generic.HashSet<string> { "CreatedBy", "CreatedAt", "UpdatedBy", "UpdatedAt" };
                Meta.ListProperties.RemoveAll(p => auditNames.Contains(p.PropertyName));

                var p1 = BindPropertyInternal("CreatedBy", typeof(string));
                new PropertyBuilder<TEntity, string>(p1).Header("创建人").Readonly();

                var p2 = BindPropertyInternal("CreatedAt", typeof(DateTime));
                new PropertyBuilder<TEntity, DateTime>(p2).Header("创建时间").Readonly();

                var p3 = BindPropertyInternal("UpdatedBy", typeof(string));
                new PropertyBuilder<TEntity, string>(p3).Header("修改人").Readonly();

                var p4 = BindPropertyInternal("UpdatedAt", typeof(DateTime));
                new PropertyBuilder<TEntity, DateTime>(p4).Header("修改时间").Readonly();
            }
            finally
            {
                _viewContext = oldContext;
            }
        }

        public class ToolbarBuilder
        {
            private readonly EntityViewMeta _viewMeta;

            public ToolbarBuilder(EntityViewMeta viewMeta)
            {
                _viewMeta = viewMeta;
            }

            public CommandPermissionGroup ForCommands(params CommandBuilder[] commands)
            {
                if (commands == null || commands.Length == 0 || commands.Any(c => c == null || !_viewMeta.Commands.Contains(c.Metadata)))
                    throw new ArgumentException("请选择当前工具栏中的命令。", nameof(commands));
                return new CommandPermissionGroup(commands.Distinct().ToArray());
            }

            private string ResourcePerm(string action)
                => PermissionCodes.ForAction(_viewMeta.ModuleKey, _viewMeta.EntityName, action);

        public CommandBuilder AddCreateCommand(string label = "新增", string? code = null)
        {
            var meta = new EntityCommandMeta { Code = code ?? $"{_viewMeta.EntityName}_Add", Label = label, BuiltInAction = "AddRow", Appearance = "stealth", RequireParent = true, PermissionCode = ResourcePerm("Add") };
            _viewMeta.Commands.Add(meta);
            return new CommandBuilder(meta);
        }

        /// <summary>
        /// 工具栏「修改」按钮。弹窗模式下打开编辑弹窗；行内编辑模式下激活该行编辑。权限码 <c>CMD.{Module}.{Entity}.Edit</c>。
        /// </summary>
        public CommandBuilder AddEditCommand(string label = "修改", string? code = null)
        {
            var meta = new EntityCommandMeta
            {
                Code = code ?? $"{_viewMeta.EntityName}_Edit",
                Label = label,
                Icon = "fluent:edit-16-regular",
                BuiltInAction = "EditRow",
                Appearance = "stealth",
                RequireParent = false,
                PermissionCode = ResourcePerm("Edit")
            };
            _viewMeta.Commands.Add(meta);
            return new CommandBuilder(meta);
        }

        /// <summary>
        /// 工具栏「详情」按钮。用于打开单据记录页 RecordView。权限码 <c>CMD.{Module}.{Entity}.View</c>。
        /// </summary>
        public CommandBuilder AddDetailCommand(string label = "详情", string? code = null)
        {
            var meta = new EntityCommandMeta
            {
                Code = code ?? $"{_viewMeta.EntityName}_Detail",
                Label = label,
                Icon = "fluent:open-16-regular",
                BuiltInAction = "OpenRecordView",
                Appearance = "stealth",
                RequireParent = false,
                PermissionCode = ResourcePerm("View")
            };
            _viewMeta.Commands.Add(meta);
            return new CommandBuilder(meta);
        }

        /// <summary>
        /// 工具栏「保存」按钮。权限码 <c>CMD.{Module}.{Entity}.Save</c> 表示修改已有行；按钮是否出现由新增/修改/删除任一决定。
        /// </summary>
        public CommandBuilder AddSaveCommand(string label = "保存", string? code = null)
        {
            var meta = new EntityCommandMeta { Code = code ?? $"{_viewMeta.EntityName}_Save", Label = label, BuiltInAction = "SaveData", Appearance = "stealth", RequireParent = true, PermissionCode = ResourcePerm("Save") };
            _viewMeta.Commands.Add(meta);
            return new CommandBuilder(meta);
        }

        public CommandBuilder AddDeleteCommand(string label = "删除", string? code = null)
        {
            var meta = new EntityCommandMeta { Code = code ?? $"{_viewMeta.EntityName}_Delete", Label = label, BuiltInAction = "DeleteRow", Appearance = "stealth", RequireParent = false, PermissionCode = ResourcePerm("Delete") };
            _viewMeta.Commands.Add(meta);
            return new CommandBuilder(meta);
        }

        public CommandGroupBuilder AddExportCommand(string label = "导出", string? code = null)
        {
            var groupCode = string.IsNullOrWhiteSpace(code) ? $"{_viewMeta.EntityName}_Export" : code.Trim();
            var group = AddGroup(groupCode, label).HasIcon("fluent:arrow-download-24-regular");
            var permission = ResourcePerm("Export");
            AddExportItem(groupCode, permission, "Selected", "导出选中数据", "fluent:checkbox-checked-24-regular", "ExportSelected");
            AddExportItem(groupCode, permission, "All", "导出筛选全量", "fluent:database-search-24-regular", "ExportAll");
            AddExportItem(groupCode, permission, "CurrentPage", "导出当前页", "fluent:document-page-number-24-regular", "ExportCurrentPage");
            return group;
        }

        private void AddExportItem(string groupCode, string permission, string suffix, string label, string icon, string action)
        {
            _viewMeta.Commands.Add(new EntityCommandMeta
            {
                Code = $"{groupCode}_{suffix}",
                Label = label,
                Icon = icon,
                BuiltInAction = action,
                Appearance = "stealth",
                RequireParent = false,
                PermissionCode = permission,
                Group = groupCode
            });
        }

        public CommandBuilder AddImportCommand(string label = "导入", string? code = null)
        {
            var meta = new EntityCommandMeta
            {
                Code = code ?? $"{_viewMeta.EntityName}_Import",
                Label = label,
                Icon = "fluent:arrow-upload-24-regular",
                BuiltInAction = "ImportData",
                Appearance = "stealth",
                RequireParent = false,
                PermissionCode = ResourcePerm("Import")
            };
            _viewMeta.Commands.Add(meta);
            return new CommandBuilder(meta);
        }

        public void AddStandardCommands(string addLabel = "新增", string editLabel = "修改", string saveLabel = "保存", string deleteLabel = "删除")
        {
            AddCreateCommand(addLabel);
            AddEditCommand(editLabel);
            AddSaveCommand(saveLabel);
            AddDeleteCommand(deleteLabel);
            AddExportCommand();
            AddImportCommand();
        }

        public CommandBuilder AddCommand(string code, string label)
        {
            var meta = new EntityCommandMeta { Code = code, Label = label, Appearance = "stealth", PermissionCode = ResourcePerm(code) };
            _viewMeta.Commands.Add(meta);
            return new CommandBuilder(meta);
        }

        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Type, ACLPlugins.Commands.CommandAttribute?> _commandAttrCache = new();

        public CommandBuilder AddCommand<THandler>(string? label = null) where THandler : ACLPlugins.Commands.ICommandHandler
        {
            var handlerType = typeof(THandler);
            var code = handlerType.FullName ?? handlerType.Name;
            
            // 使用 ConcurrentDictionary 静态缓存，反射仅在首次运行一次，后续零反�?
            var attr = _commandAttrCache.GetOrAdd(handlerType, t => t.GetCustomAttribute<ACLPlugins.Commands.CommandAttribute>());

            var commandName = handlerType.Name.EndsWith("Handler") ? handlerType.Name[..^"Handler".Length] : handlerType.Name;
            var finalLabel = label ?? attr?.Label ?? commandName;
            var builder = AddCommand(code, finalLabel);

            var commandMeta = _viewMeta.Commands.FirstOrDefault(c => c.Code == code);
            if (commandMeta != null)
            {
                commandMeta.PermissionCode = attr?.PermissionCode ?? ResourcePerm(commandName);
                commandMeta.AllowAnonymous = attr?.AllowAnonymous ?? false;
                commandMeta.RequiresBlazorCircuit = attr?.RequiresBlazorCircuit ?? false;
                if (!string.IsNullOrEmpty(attr?.Description))
                {
                    commandMeta.Description = attr.Description;
                }
            }

            if (attr != null)
            {
                if (!string.IsNullOrEmpty(attr.Icon)) builder.HasIcon(attr.Icon);
                if (!string.IsNullOrEmpty(attr.Appearance)) builder.WithAppearance(attr.Appearance);
            }

            var scriptUrl = attr?.ScriptUrl;
            if (string.IsNullOrEmpty(scriptUrl))
            {
                var assemblyName = handlerType.Assembly.GetName().Name;
                scriptUrl = $"/_content/{assemblyName}/commands/{commandName}Command.js";
            }
            
            builder.WithCommandJs(scriptUrl);

            return builder;
        }

        /// <summary>声明一个工具栏下拉。成员用 <see cref="CommandBuilder.InGroup"/> 放进来。</summary>
        public CommandGroupBuilder AddGroup(string code, string label)
        {
            if (string.IsNullOrWhiteSpace(code))
                throw new ArgumentException("按钮分组需要编码。", nameof(code));
            if (string.IsNullOrWhiteSpace(label))
                throw new ArgumentException("按钮分组需要标题。", nameof(label));
            code = code.Trim();
            if (_viewMeta.CommandGroups.Any(group => string.Equals(group.Code, code, StringComparison.Ordinal)))
                throw new InvalidOperationException($"按钮分组 {code} 已经声明过。");
            var meta = new CommandGroupMeta { Code = code, Label = label, Appearance = "stealth" };
            _viewMeta.CommandGroups.Add(meta);
            return new CommandGroupBuilder(this, meta);
        }

        internal void EnsureGroups()
        {
            var declared = new HashSet<string>(
                _viewMeta.CommandGroups.Select(group => group.Code),
                StringComparer.Ordinal);
            foreach (var command in _viewMeta.Commands)
            {
                if (string.IsNullOrEmpty(command.Group)) continue;
                if (!declared.Contains(command.Group))
                    throw new InvalidOperationException($"命令「{command.Label}」的分组 {command.Group} 还没有声明。先 AddGroup。");
            }
            foreach (var code in declared)
            {
                if (!_viewMeta.Commands.Any(command => string.Equals(command.Group, code, StringComparison.Ordinal)))
                    throw new InvalidOperationException($"按钮分组 {code} 里没有命令。");
            }
        }

        public sealed class CommandGroupBuilder
        {
            private readonly ToolbarBuilder _toolbar;
            private readonly CommandGroupMeta _meta;

            internal CommandGroupBuilder(ToolbarBuilder toolbar, CommandGroupMeta meta)
            {
                _toolbar = toolbar;
                _meta = meta;
            }

            public CommandGroupBuilder HasIcon(string icon)
            {
                _meta.Icon = icon ?? "";
                return this;
            }

            public CommandGroupBuilder WithAppearance(string appearance)
            {
                _meta.Appearance = string.IsNullOrWhiteSpace(appearance) ? "stealth" : appearance;
                return this;
            }

            public CommandBuilder AddCommand(string code, string label)
                => _toolbar.AddCommand(code, label).InGroup(_meta.Code);

            public CommandBuilder AddCommand<THandler>(string? label = null) where THandler : ACLPlugins.Commands.ICommandHandler
                => _toolbar.AddCommand<THandler>(label).InGroup(_meta.Code);
        }
    }

        private EntityPropertyMeta CreatePropertyMeta(string propName, Type propType)
        {
            var meta = new EntityPropertyMeta { PropertyName = propName, Label = propName };
            if (propType != null) PropertyEditorInference.Apply(meta, propType);
            ApplyEmailValidation(meta, propName);
            ApplyDefaultValue(meta, propName);
            return meta;
        }

        private void ApplyDefaultValue(EntityPropertyMeta meta, string propName)
        {
            if (meta.HasDefaultValue) return;

            // 1. 尝试从 ManagedPropertyRepository 获取实体注册的 PropertyMetadata.DefaultValue
            var registeredProps = ManagedPropertyRepository.Instance.GetProperties(typeof(TEntity));
            var regProp = registeredProps.FirstOrDefault(p => string.Equals(p.Name, propName, StringComparison.OrdinalIgnoreCase));
            if (regProp != null)
            {
                var metaProp = regProp.GetType().GetProperty("Metadata");
                var metadata = metaProp?.GetValue(regProp);
                if (metadata != null)
                {
                    var defValProp = metadata.GetType().GetProperty("DefaultValue");
                    var defVal = defValProp?.GetValue(metadata);
                    if (!IsUnspecifiedMetadataDefault(defVal, regProp.PropertyType))
                    {
                        meta.DefaultValue = defVal;
                        meta.HasDefaultValue = true;
                        return;
                    }
                }
            }

            // 2. 尝试从 [DefaultValue(...)] 特性获取
            var clrProp = typeof(TEntity).GetProperty(propName);
            if (clrProp != null)
            {
                var defAttr = clrProp.GetCustomAttribute<DefaultValueAttribute>();
                if (defAttr != null && defAttr.Value != null)
                {
                    meta.DefaultValue = defAttr.Value;
                    meta.HasDefaultValue = true;
                }
            }
        }

        /// <summary>
        /// PropertyMetadata.DefaultValue 未赋值时，值类型仍是 CLR default（enum=0、DateTime=MinValue）。
        /// 不能当成「页面默认值」，否则没写 .DefaultValue() 的枚举也会 HasDefaultValue=true。
        /// </summary>
        private static bool IsUnspecifiedMetadataDefault(object? defVal, Type propertyType)
        {
            if (defVal == null) return true;
            var type = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
            if (!type.IsValueType) return false;
            var clrDefault = Activator.CreateInstance(type);
            return Equals(defVal, clrDefault);
        }

        private void ApplyEmailValidation(EntityPropertyMeta meta, string propName)
        {
            var clrProp = typeof(TEntity).GetProperty(propName);
            var email = clrProp?.GetCustomAttribute<EmailAttribute>();
            if (email == null) return;
            if (meta.ValidationRules.Any(r => r.Kind == UiValidationKind.Regex && r.Pattern == EmailAttribute.OptionalPattern))
                return;

            var display = clrProp!.GetCustomAttribute<DisplayAttribute>()?.Name ?? meta.Label ?? propName;
            meta.ValidationRules.Add(new UiValidationRuleMeta
            {
                Kind = UiValidationKind.Regex,
                Pattern = EmailAttribute.OptionalPattern,
                Message = ValidationMessages.For(typeof(TEntity).Assembly, email, display),
                EvaluateOn = UiRuleEvaluateTrigger.OnBlur
            });
        }

        /// <summary>
        /// 按视图上下文隔离属性元数据，避免 Query 的 Like/DateRange 等配置污染 List/Details。
        /// </summary>
        private static EntityPropertyMeta ClonePropertyMeta(EntityPropertyMeta source)
        {
            return new EntityPropertyMeta
            {
                PropertyName = source.PropertyName,
                Label = source.Label,
                IsReadonly = source.IsReadonly,
                IsReadonlyOnUpdate = source.IsReadonlyOnUpdate,
                IsReadonlyOnInsert = source.IsReadonlyOnInsert,
                IsFixedColumn = source.IsFixedColumn,
                IsTreeNode = source.IsTreeNode,
                EditorType = source.EditorType,
                QueryOperator = source.QueryOperator,
                RowSpan = source.RowSpan,
                ColSpan = source.ColSpan,
                Row = source.Row,
                Column = source.Column,
                Group = source.Group,
                GroupStyle = source.GroupStyle,
                IsRequired = source.IsRequired,
                SearchOnEnter = source.SearchOnEnter,
                IsSortable = source.IsSortable,
                MergeCells = source.MergeCells,
                Align = source.Align,
                IsMultiSelect = source.IsMultiSelect,
                AutoComplete = source.AutoComplete,
                MaxWidth = source.MaxWidth,
                Width = source.Width,
                MinWidth = source.MinWidth,
                EnumOptions = source.EnumOptions == null ? null : new List<ACLPlugins.Abstractions.Extensions.EnumOption>(source.EnumOptions),
                Selection = source.Selection?.Clone(),
                DependsOn = source.DependsOn == null ? null : new List<string>(source.DependsOn),
                ConfirmOnChange = source.ConfirmOnChange,
                DefaultValue = source.DefaultValue,
                HasDefaultValue = source.HasDefaultValue,
                DynamicRules = source.DynamicRules.Select(r => r.Clone()).ToList(),
                ValidationRules = source.ValidationRules.Select(r => r.Clone()).ToList(),
                EditorSwitchRules = source.EditorSwitchRules.Select(r => r.Clone()).ToList(),
                RuleDependencies = source.RuleDependencies == null ? new List<string>() : new List<string>(source.RuleDependencies),
                CellComponent = source.CellComponent,
                LinkUrlTemplate = source.LinkUrlTemplate,
                LinkTitleTemplate = source.LinkTitleTemplate,
                LinkTarget = source.LinkTarget,
                Tooltip = source.Tooltip,
                InfoPlacement = source.InfoPlacement
            };
        }

        private EntityPropertyMeta BindPropertyInternal(string propName, Type propType)
        {
            var template = Meta.Properties.FirstOrDefault(p => p.PropertyName == propName);
            if (template == null)
            {
                template = CreatePropertyMeta(propName, propType);
                if (_activeGroup != null)
                {
                    template.Group = _activeGroup.Name;
                    template.GroupStyle = _activeGroup.Style.ToString();
                }
                Meta.Properties.Add(template);
            }
            else if (_activeGroup != null)
            {
                template.Group = _activeGroup.Name;
                template.GroupStyle = _activeGroup.Style.ToString();
            }

            // Global 上下文直接改模板（供后续各视图克隆默认值）；不写入 Query/List/Details。
            if (_viewContext == "Global") return template;

            var targetList = _viewContext switch
            {
                "Query" => Meta.QueryProperties,
                "List" => Meta.ListProperties,
                "Details" => Meta.DetailProperties,
                "Import" => Meta.ImportProperties,
                _ => null
            };

            if (targetList == null) return template;

            var existingInContext = targetList.FirstOrDefault(p => p.PropertyName == propName);
            if (existingInContext != null)
            {
                if (_activeGroup != null)
                {
                    existingInContext.Group = _activeGroup.Name;
                    existingInContext.GroupStyle = _activeGroup.Style.ToString();
                }
                return existingInContext;
            }

            var clone = ClonePropertyMeta(template);
            if (_activeGroup != null)
            {
                clone.Group = _activeGroup.Name;
                clone.GroupStyle = _activeGroup.Style.ToString();
            }
            targetList.Add(clone);
            return clone;
        }

        public PropertyBuilder<TEntity, TProperty> BindProperty<TProperty>(IViewProperty<TProperty> property)
        {
            var meta = BindPropertyInternal(property.Name, typeof(TProperty));
            return new PropertyBuilder<TEntity, TProperty>(meta);
        }

        public PropertyBuilder<TEntity, TProperty> BindProperty<TProperty>(Expression<Func<TEntity, TProperty>> expression)
        {
            var propName = GetMemberInfo(expression).Name;
            var meta = BindPropertyInternal(propName, typeof(TProperty));
            return new PropertyBuilder<TEntity, TProperty>(meta);
        }

        public ViewBuilder<TEntity> DefaultSort<TProperty>(Expression<Func<TEntity, TProperty>> expression, bool ascending = false)
        {
            var propName = GetMemberInfo(expression).Name;
            Meta.DefaultSortField = propName;
            Meta.IsAscending = ascending;
            Meta.DefaultSortRules.Add(new SortRuleMeta { PropertyName = propName, IsAscending = ascending });
            return this;
        }

        public ViewBuilder<TEntity> OrderByDescending<TProperty>(Expression<Func<TEntity, TProperty>> expression)
            => DefaultSort(expression, ascending: false);

        public ViewBuilder<TEntity> OrderBy<TProperty>(Expression<Func<TEntity, TProperty>> expression)
            => DefaultSort(expression, ascending: true);

        /// <summary>
        /// 排序模式：true 服务端排序，false 客户端排序（默认）
        /// </summary>
        public ViewBuilder<TEntity> ServerSort(bool isServer = true)
        {
            Meta.IsServerSort = isServer;
            return this;
        }

        public ViewBuilder<TEntity> EagerLoad<TProperty>(Expression<Func<TEntity, TProperty>> expression)
        {
            var propName = GetMemberInfo(expression).Name;
            if (!Meta.EagerLoadProperties.Contains(propName))
            {
                Meta.EagerLoadProperties.Add(propName);
            }
            return this;
        }

        /// <summary>
        /// 注册列表行变更脚本（模块需 export <c>onCellChange</c>）。
        /// </summary>
        public ViewBuilder<TEntity> WithClientScript(string scriptUrl)
        {
            if (string.IsNullOrWhiteSpace(scriptUrl))
                throw new ArgumentException("脚本地址不能为空。", nameof(scriptUrl));
            if (!Meta.ClientScripts.Contains(scriptUrl, StringComparer.OrdinalIgnoreCase))
                Meta.ClientScripts.Add(scriptUrl);
            return this;
        }

        public ChildPropertyBuilder<TEntity, TChild> BindChildProperty<TChild>(Expression<Func<TEntity, IEnumerable<TChild>>> expression)
        {
            var member = GetMemberInfo(expression);
            var propName = member.Name;
            var childType = typeof(TChild);

            var existing = Meta.Children.FirstOrDefault(p => p.PropertyName == propName);
            if (existing == null)
            {
                existing = new EntityChildMeta 
                { 
                    PropertyName = propName, 
                    Label = propName,
                    ChildEntityName = childType.Name,
                    ParentField = ResolveParentForeignKeyField(childType, typeof(TEntity))
                };
                Meta.Children.Add(existing);
            }
            else if (existing.Attached)
            {
                throw new InvalidOperationException($"{propName} 已用 AttachChild 声明为附加子表，不能再 BindChildProperty。");
            }
            else if (string.IsNullOrEmpty(existing.ParentField))
            {
                existing.ParentField = ResolveParentForeignKeyField(childType, typeof(TEntity));
            }

            return new ChildPropertyBuilder<TEntity, TChild>(existing);
        }

        /// <summary>
        /// 附加子表：实体上的只读导航列表挂成列表页下方的页签，按子实体的 <c>[ParentId]</c> 过滤。
        /// 不进弹窗，不随父记录提交。
        /// </summary>
        public AttachedChildBuilder<TEntity, TChild> AttachChild<TChild>(Expression<Func<TEntity, IEnumerable<TChild>>> expression)
            => AttachChildCore<TChild>(GetMemberInfo(expression).Name,
                ResolveParentForeignKeyField(typeof(TChild), typeof(TEntity)));

        /// <summary>
        /// 附加子表：父实体上没有这个列表。默认 <paramref name="parentField"/> 是子表外键，
        /// 查询条件为「该字段 = 当前行 Id」。若关联键不是父行 Id（如按组织编码），
        /// 可传子表页的过滤参数名，并由该页 <c>UseFilterParameter</c> + <c>OnQuerying</c> 解析。
        /// Layout 用 <c>.Child(name)</c> 引用。不进弹窗，不随父记录提交。
        /// </summary>
        public AttachedChildBuilder<TEntity, TChild> AttachChild<TChild>(string name, string parentField)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("子表名不能为空。", nameof(name));
            if (string.IsNullOrWhiteSpace(parentField))
                throw new ArgumentException("附加子表必须指定过滤字段。", nameof(parentField));
            return AttachChildCore<TChild>(name.Trim(), parentField.Trim());
        }

        private AttachedChildBuilder<TEntity, TChild> AttachChildCore<TChild>(string name, string parentField)
        {
            var meta = Meta.Children.FirstOrDefault(c => string.Equals(c.PropertyName, name, StringComparison.Ordinal));
            if (meta == null)
            {
                meta = new EntityChildMeta { PropertyName = name, Label = name };
                Meta.Children.Add(meta);
            }
            else if (!meta.Attached)
            {
                throw new InvalidOperationException($"{name} 已用 BindChildProperty 声明为随父保存的子表，不能再 AttachChild。");
            }
            meta.ChildEntityName = typeof(TChild).Name;
            meta.ParentField = parentField;
            meta.Attached = true;
            return new AttachedChildBuilder<TEntity, TChild>(meta);
        }

        private static string ResolveParentForeignKeyField(Type childType, Type parentType)
        {
            RuntimeHelpers.RunClassConstructor(childType.TypeHandle);

            // 软连接会让同一实体在多个程序集里各有一份 Type，仓库按 Type 实例索引会 miss。
            // 先读本类型上声明的 Parent RefId 静态字段，再回退仓库；都没有则用 {父类型名}Id。
            foreach (var field in childType.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy))
            {
                if (field.GetValue(null) is IRefIdProperty { ReferenceType: ReferenceType.Parent } declared)
                    return declared.Name;
            }

            var fromRepo = ManagedPropertyRepository.Instance.GetProperties(childType)
                .OfType<IRefIdProperty>()
                .FirstOrDefault(p => p.ReferenceType == ReferenceType.Parent);
            return fromRepo?.Name ?? parentType.Name + "Id";
        }

        // Dummy methods to support the syntax in the reference code
        public IDisposable OrderProperties()
        {
            return new DummyDisposable();
        }

        /// <summary>
        /// 设置该页面新增与修改的编辑模式（行内 Inline / 弹窗 Dialog / 页签 Tab）。
        /// 默认行内；Tab 模式直接将本页 OnDetails 表单与子表在新页签中全屏打开。
        /// </summary>
        public void SetEditMode(EditMode mode)
        {
            Meta.EditMode = mode;
        }


        /// <summary>
        /// 声明使用指定的 ContentView 作为表单编辑提供者（彻底消除列表 OnDetails 与单据 OnContent 的重复定义）。
        /// 无论当前是 Tab、Dialog 还是 Inline 模式，均自动复用该 ContentView 的表单元数据（字段、分组、子表与校验）。
        /// </summary>
        public void EditWith<TContentView>(EditMode mode = EditMode.Dialog)
            where TContentView : class, IContentView<TEntity>, new()
        {
            Meta.EditMode = mode;
            Meta.RecordViewCode = PageViewLocator.ResolveViewCode<TContentView>();
            Meta.EditContentViewType = typeof(TContentView);
        }

        /// <summary>
        /// 在 OnGlobal 中声明页面布局树，须在 <c>BindChildProperty</c> / <c>AttachChild</c> 之后调用。
        /// </summary>
        public void Layout(Action<PageLayoutBuilder<TEntity>> configure)
        {
            var builder = new PageLayoutBuilder<TEntity>();
            configure(builder);
            Meta.Layout = builder.Build(Meta);
        }
        /// <summary>
        /// 列表左侧挂一棵树，点击节点把 <c>treeCategoryId eq {id}</c> 交给 OnQuerying。
        /// </summary>
        public void UseFilterTree<TTree>(Action<ListFilterTreeMeta>? configure = null)
        {
            var meta = new ListFilterTreeMeta
            {
                EntityName = typeof(TTree).Name
            };
            configure?.Invoke(meta);
            if (string.IsNullOrWhiteSpace(meta.EntityName))
                meta.EntityName = typeof(TTree).Name;
            Meta.FilterTree = meta;
            UseFilterParameter(meta.FilterParameter);
        }

        /// <summary>声明当前实体列表使用树形表格 (TreeGrid) 呈现。</summary>
        public void UseTreeGrid(Action<TreeGridMeta>? configure = null)
        {
            var meta = new TreeGridMeta();
            configure?.Invoke(meta);
            Meta.TreeGrid = meta;
        }

        /// <summary>强类型指定父级字段（如 x => x.ParentId），开启树形表格呈现。</summary>
        public void UseTreeGrid<TParent>(
            Expression<Func<TEntity, TParent>> parentProperty,
            Action<TreeGridMeta>? configure = null)
        {
            var propName = GetMemberInfo(parentProperty).Name;
            var camel = string.IsNullOrEmpty(propName)
                ? "parentId"
                : char.ToLowerInvariant(propName[0]) + propName[1..];
            var meta = new TreeGridMeta
            {
                ParentField = camel,
                Transform = true
            };
            configure?.Invoke(meta);
            Meta.TreeGrid = meta;
        }

        /// <summary>
        /// 声明本页自己处理的过滤参数，例如 <c>definitionName</c>：在 OnQuerying 里读 filter 换成真实条件。
        /// 只放行声明过的名字；和实体字段同名的不会被拿走，照常按字段过滤。
        /// </summary>
        public void UseFilterParameter(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            if (!Meta.FilterParameters.Contains(name, StringComparer.OrdinalIgnoreCase))
                Meta.FilterParameters.Add(name);
        }

        /// <summary>当前页选中行可维护附件（OwnerType=实体名，OwnerId=行 Id）。</summary>
        public void UseAttachments()
        {
            Meta.ShowAttachments = true;
        }

        /// <summary>导入时用这些列匹配已有记录。匹配到则修改，匹配不到则新增。</summary>
        public void UpdateExisting<TProperty>(Expression<Func<TEntity, TProperty>> property)
        {
            Meta.ImportMatchProperties.Add(GetMemberName(property));
        }

        /// <summary>下载导入模板时返回插件 wwwroot/Templates 下的这份文件；其它语言放在 Templates/{语言}/ 下同名文件。</summary>
        public void UseImportTemplate(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(new[] { '/', '\\' }) >= 0)
                throw new ArgumentException("UseImportTemplate takes a file name under wwwroot/Templates, without folders.", nameof(fileName));
            Meta.ImportTemplateFile = fileName;
        }

        public void HideCheckbox() { Meta.ShowCheckbox = false; }
        /// <summary>显示勾选列，用于批量删除/导出选中/命令多选。默认不显示。</summary>
        public void ShowCheckbox(bool show = true) { Meta.ShowCheckbox = show; }
        public void HideSeq() { Meta.ShowSeq = false; }
        public void ShowSeq(bool show = true) { Meta.ShowSeq = show; }

        /// <summary>本页作为子表页签时也显示 OnQuery 查询栏，用于大子表内搜索（查询条件与父行过滤一起生效）。</summary>
        public void ShowQueryInChildTab(bool show = true) { Meta.ShowQueryInChildTab = show; }
        public void ShowChildrenWhenUnselected(bool show = true) { Meta.ShowChildrenWhenUnselected = show; }

        public void AllowRowDrag(bool allow = true) { Meta.AllowRowDrag = allow; }

        /// <summary>
        /// 点「新增」时把空白行插到第一行或最后一行。不调用时默认第一行。主表和子表都生效；子表写在子页面上。
        /// </summary>
        public void InsertNewRowAt(NewRowPosition position) { Meta.NewRowPosition = position; }
        public void HasDelegate(object property) { }
        public void DefineFormChildSaveMode(object mode) { }
        public void ConfigureToolbar(Action<ToolbarBuilder> configure)
        {
            CustomToolbarConfigured = true;
            var builder = new ToolbarBuilder(Meta);
            configure(builder);
            builder.EnsureGroups();
        }


        private MemberInfo GetMemberInfo<T, U>(Expression<Func<T, U>> expression)
        {
            if (expression.Body is MemberExpression memberExp)
                return memberExp.Member;
            if (expression.Body is UnaryExpression unaryExp && unaryExp.Operand is MemberExpression operandExp)
                return operandExp.Member;
            throw new ArgumentException("Expression is not a member access", nameof(expression));
        }

        private class DummyDisposable : IDisposable { public void Dispose() { } }
    }

    public abstract class PageViewConfig<TModel>
    {
        public ViewBuilder<TModel> View { get; private set; }

        protected PageViewConfig()
        {
            View = new ViewBuilder<TModel>();
            View.Meta.ModuleKey = PermissionCodes.ModuleFromAssembly(GetType().Assembly);
            View.Meta.ModuleCode = GetType().Assembly.GetName().Name ?? string.Empty;
            View.Meta.PageViewClass = GetType().Name;
        }

        public virtual EntityViewMeta Build()
        {
            // 每次 Build 都从干净状态开始，避免 ViewMeta 被多次访问时字段/按钮翻倍
            View = new ViewBuilder<TModel>();
            View.Meta.ModuleKey = PermissionCodes.ModuleFromAssembly(GetType().Assembly);
            View.Meta.ModuleCode = GetType().Assembly.GetName().Name ?? string.Empty;
            View.Meta.PageViewClass = GetType().Name;

            InitializeDefaults();

            View.SetContext("Global");
            OnGlobal();
            View.SetContext("List");
            OnList();
            View.SetContext("Details");
            OnDetails();
            View.SetContext("Query");
            OnQuery();
            View.SetContext("Import");
            OnImport();

            if (View.Meta.EditContentViewType != null)
            {
                var contentMeta = PageViewLocator.BuildMeta((object)Activator.CreateInstance(View.Meta.EditContentViewType)!);
                if (contentMeta != null)
                {
                    if (string.IsNullOrWhiteSpace(View.Meta.RecordViewCode))
                    {
                        View.Meta.RecordViewCode = contentMeta.ViewCode;
                    }

                    if (View.Meta.DetailProperties.Count == 0 && contentMeta.DetailProperties.Count > 0)
                    {
                        View.Meta.DetailProperties.AddRange(contentMeta.DetailProperties);
                    }

                    if (View.Meta.Groups.Count == 0 && contentMeta.Groups.Count > 0)
                    {
                        View.Meta.Groups.AddRange(contentMeta.Groups);
                        View.Meta.DefaultGroupStyle = contentMeta.DefaultGroupStyle;
                    }

                    if (string.IsNullOrWhiteSpace(View.Meta.ColumnDefinitions) && !string.IsNullOrWhiteSpace(contentMeta.ColumnDefinitions))
                    {
                        View.Meta.ColumnDefinitions = contentMeta.ColumnDefinitions;
                    }

                    if (contentMeta.FormColumns > 0)
                    {
                        View.Meta.FormColumns = Math.Max(View.Meta.FormColumns, contentMeta.FormColumns);
                    }

                    if (string.IsNullOrWhiteSpace(View.Meta.DialogWidth) && !string.IsNullOrWhiteSpace(contentMeta.DialogWidth))
                    {
                        View.Meta.DialogWidth = contentMeta.DialogWidth;
                    }

                    if (string.IsNullOrWhiteSpace(View.Meta.DialogHeight) && !string.IsNullOrWhiteSpace(contentMeta.DialogHeight))
                    {
                        View.Meta.DialogHeight = contentMeta.DialogHeight;
                    }

                    if (View.Meta.Children.Count == 0 && contentMeta.Children.Count > 0)
                    {
                        View.Meta.Children.AddRange(contentMeta.Children);
                    }
                }
            }

            if (View.Meta.ShowAuditProperties)
            {
                View.AppendAuditPropertiesAtEnd();
            }

            // 彻底由后端 C# 决定表单网格总列数：自动根据后端声明的最大 GridColumn 和 ColSpan 计算
            if (View.Meta.DetailProperties != null && View.Meta.DetailProperties.Count > 0)
            {
                var maxCol = View.Meta.DetailProperties
                    .Where(p => p.Column.HasValue && p.Column.Value > 0)
                    .Select(p => p.Column.Value + (p.ColSpan > 1 ? p.ColSpan - 1 : 0))
                    .DefaultIfEmpty(0)
                    .Max();

                if (maxCol > 0)
                {
                    View.Meta.FormColumns = Math.Max(View.Meta.FormColumns, maxCol);
                }
            }
            
            // Fallback for toolbar if user didn't configure it (按虚方法 ShouldAddDefaultToolbar 多态决定)
            if (!View.CustomToolbarConfigured && View.Meta.Commands.Count == 0 && ShouldAddDefaultToolbar())
            {
                var builder = new ViewBuilder<TModel>.ToolbarBuilder(View.Meta);
                builder.AddStandardCommands();
            }

            // 确保页面配置齿轮按钮永远位于工具栏命令末尾（不侵占业务按钮第 1 位）
            var drawerCmd = View.Meta.Commands.FirstOrDefault(c => c.Code == ACLPlugins.Core.PageConfig.PageConfigConstants.DrawerCommandCode);
            if (drawerCmd != null && View.Meta.Commands.Count > 1)
            {
                View.Meta.Commands.Remove(drawerCmd);
                View.Meta.Commands.Add(drawerCmd);
            }

            EntityViewMetaRuleEnricher.Enrich(View.Meta);

            if (string.IsNullOrWhiteSpace(View.Meta.ViewCode))
            {
                View.Meta.ViewCode = View.Meta.EntityName;
            }
            else if (View.Meta.IsRecordView && !View.Meta.ViewCodeIsExplicit)
            {
                View.Meta.ViewCodeIsExplicit = true;
            }

            foreach (var route in View.Meta.RouteKeys)
                route.ViewCode = View.Meta.ViewCode;

            ACLPlugins.Core.PageConfig.PageConfigPermissions.Stamp(View.Meta);

            return View.Meta;
        }

        /// <summary>
        /// 视图重建后、OnGlobal 调用前的默认值初始化扩展点（ContentView 在此挂载 IsContentView 与推导 ViewCode）。
        /// </summary>
        protected virtual void InitializeDefaults() { }

        /// <summary>
        /// 决定未显式配置工具栏时是否自动补充默认列表工具栏命令（增删改查等）。
        /// 列表页默认返回 true；ContentView 默认重写返回 false。
        /// </summary>
        protected virtual bool ShouldAddDefaultToolbar() => true;

        protected virtual void OnGlobal() { }
        protected virtual void OnList() { }
        protected virtual void OnDetails() { }
        protected virtual void OnQuery() { }
        /// <summary>
        /// 声明通用 Excel 导入列。不重写时回退为表单（OnDetails）可写标量字段。
        /// </summary>
        protected virtual void OnImport() { }
    }

}
