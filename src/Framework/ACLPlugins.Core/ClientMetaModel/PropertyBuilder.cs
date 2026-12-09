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
}
