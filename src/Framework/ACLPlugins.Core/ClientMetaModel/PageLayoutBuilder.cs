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

}
