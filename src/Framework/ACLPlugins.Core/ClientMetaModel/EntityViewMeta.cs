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

        /// <summary>深拷贝属性元数据，用于按视图上下文隔离 Query/List/Details/Import 配置。</summary>
        public EntityPropertyMeta Clone() => new()
        {
            PropertyName = PropertyName,
            Label = Label,
            IsReadonly = IsReadonly,
            IsReadonlyOnUpdate = IsReadonlyOnUpdate,
            IsReadonlyOnInsert = IsReadonlyOnInsert,
            IsFixedColumn = IsFixedColumn,
            IsTreeNode = IsTreeNode,
            EditorType = EditorType,
            QueryOperator = QueryOperator,
            RowSpan = RowSpan,
            ColSpan = ColSpan,
            Row = Row,
            Column = Column,
            Group = Group,
            GroupStyle = GroupStyle,
            IsRequired = IsRequired,
            SearchOnEnter = SearchOnEnter,
            IsSortable = IsSortable,
            MergeCells = MergeCells,
            Align = Align,
            IsMultiSelect = IsMultiSelect,
            AutoComplete = AutoComplete,
            MaxWidth = MaxWidth,
            Width = Width,
            MinWidth = MinWidth,
            Format = Format,
            EnumOptions = EnumOptions == null ? null : new List<ACLPlugins.Abstractions.Extensions.EnumOption>(EnumOptions),
            Selection = Selection?.Clone(),
            DependsOn = DependsOn == null ? null : new List<string>(DependsOn),
            ConfirmOnChange = ConfirmOnChange,
            DefaultValue = DefaultValue,
            HasDefaultValue = HasDefaultValue,
            DynamicRules = DynamicRules.Select(r => r.Clone()).ToList(),
            ValidationRules = ValidationRules.Select(r => r.Clone()).ToList(),
            EditorSwitchRules = EditorSwitchRules.Select(r => r.Clone()).ToList(),
            RuleDependencies = RuleDependencies == null ? new List<string>() : new List<string>(RuleDependencies),
            CellComponent = CellComponent,
            LinkUrlTemplate = LinkUrlTemplate,
            LinkTitleTemplate = LinkTitleTemplate,
            LinkTarget = LinkTarget,
            Tooltip = Tooltip,
            InfoPlacement = InfoPlacement
        };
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
}
