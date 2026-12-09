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

    public partial class ViewBuilder<TEntity>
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
}
