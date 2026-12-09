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
