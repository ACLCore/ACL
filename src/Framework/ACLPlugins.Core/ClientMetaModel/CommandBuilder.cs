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
}
