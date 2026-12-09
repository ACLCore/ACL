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
    public partial class ViewBuilder<TEntity>
    {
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
    }
}
