using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text.Json;
using ACLPlugins.Core.Framework;
using ACLPlugins.Workflows.Abstractions;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 流程定义生命周期状态。用户只面对未上线/已上线/已下线三态，
    /// 历史版本是「上线」时自动留下的蓝图快照，只服务在途实例与回滚，不在列表里出现。
    /// </summary>
    public enum WorkflowDefinitionStatus
    {
        [Display(Name = "未上线")]
        Draft = 0,

        [Display(Name = "已上线")]
        Online = 1,

        [Display(Name = "已下线")]
        Offline = 2,

        [Display(Name = "历史版本")]
        Archived = 9
    }

    /// <summary>
    /// 工作流定义主表（存储流程蓝图/模板）
    /// </summary>
    [Table("WF_DEFINITION")]
    public partial class WorkflowDefinition : BaseEntity
    {
        [Required]
        [MaxLength(100)]
        [Display(Name = "流程名称")]
        public partial string Name { get; set; }

        [MaxLength(200)]
        [Display(Name = "显示标题")]
        public partial string? DisplayName { get; set; }

        [MaxLength(100)]
        [Display(Name = "发起事件标识")]
        public partial string? StartActivityName { get; set; }

        [Display(Name = "状态")]
        public partial WorkflowDefinitionStatus Status { get; set; }

        /// <summary>
        /// 当前生效的蓝图。上线后由引擎照此执行，未上线过的流程此处为骨架。
        /// </summary>
        [Required]
        [Column(TypeName = "text")]
        [Display(Name = "流程节点与连线JSON")]
        public partial string DefinitionJson { get; set; }

        /// <summary>
        /// 未上线的修改。有值表示用户改过但还没上线，线上仍按 <see cref="DefinitionJson"/> 跑。
        /// </summary>
        [Column(TypeName = "text")]
        [Display(Name = "待发布草稿")]
        public partial string? DraftJson { get; set; }

        [Display(Name = "上线次数")]
        public partial int Version { get; set; }

        /// <summary>
        /// 上线时间。新写入一律存绝对 UTC。
        /// </summary>
        [Display(Name = "上线时间")]
        public partial DateTime? OnlineAt { get; set; }

        [Display(Name = "下线时间")]
        public partial DateTime? OfflineAt { get; set; }

        [MaxLength(500)]
        [Display(Name = "变更说明")]
        public partial string? VersionNotes { get; set; }

        /// <summary>
        /// 上次触发时间。核心规范：全生命周期仅存绝对 UTC，读取时一律按 UTC 对待。
        /// 首次上线时为 null，直至第一次成功触发才写入。
        /// </summary>
        [Display(Name = "上次触发时间")]
        public partial DateTime? LastFiredAt { get; set; }

        /// <summary>
        /// 下次执行时间。核心规范：全生命周期仅存绝对 UTC，前端列表与详情统一转换为本地时区展示。
        /// </summary>
        [Display(Name = "下次执行时间")]
        public partial DateTime? NextRunAt { get; set; }

        [Computed]
        [Display(Name = "草稿待发布")]
        public bool HasPendingChanges => !string.IsNullOrWhiteSpace(DraftJson);

        /// <summary>
        /// 设计器该画哪份蓝图：有未上线的修改就画那份，否则画当前生效的。
        /// </summary>
        [Computed]
        [Display(Name = "设计器蓝图")]
        public string EditingJson => string.IsNullOrWhiteSpace(DraftJson) ? DefinitionJson : DraftJson!;

        /// <summary>
        /// 列表用的触发方式：只看生效蓝图的起点（实例怎么诞生），
        /// 不包含工序过站、报工等中途信号。蓝图读不到时退回 <see cref="StartActivityName"/>。
        /// </summary>
        [Computed]
        [Display(Name = "触发方式")]
        public string TriggerLabel => FormatTriggerLabel(this);

        private static string FormatTriggerLabel(WorkflowDefinition definition)
        {
            var labels = ReadStartTriggerLabels(definition.DefinitionJson);
            if (labels.Count > 0)
                return string.Join("、", labels);

            if (string.IsNullOrWhiteSpace(definition.StartActivityName))
                return string.Empty;

            return string.Join("、",
                definition.StartActivityName
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(name => WorkflowTriggerKinds.Format(name, null)));
        }

        private static List<string> ReadStartTriggerLabels(string? json)
        {
            var labels = new List<string>();
            if (string.IsNullOrWhiteSpace(json)) return labels;

            try
            {
                using var doc = JsonDocument.Parse(json);
                if (!TryGetArray(doc.RootElement, out var activities, "Activities"))
                    return labels;

                foreach (var activity in activities.EnumerateArray())
                {
                    if (!IsStartActivity(activity)) continue;
                    var name = ReadString(activity, "Name");
                    var displayName = ReadString(activity, "DisplayName");
                    if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(displayName))
                        continue;
                    labels.Add(WorkflowTriggerKinds.Format(name, displayName));
                }
            }
            catch (JsonException)
            {
                // 蓝图损坏时退回 StartActivityName
            }

            return labels;
        }

        private static bool TryGetArray(JsonElement element, out JsonElement value, string name)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                value = property.Value;
                return value.ValueKind == JsonValueKind.Array;
            }

            value = default;
            return false;
        }

        private static string? ReadString(JsonElement element, string name)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                return property.Value.ValueKind == JsonValueKind.String
                    ? property.Value.GetString()
                    : property.Value.ToString();
            }

            return null;
        }

        private static bool IsStartActivity(JsonElement activity)
        {
            foreach (var property in activity.EnumerateObject())
            {
                if (!string.Equals(property.Name, "IsStart", StringComparison.OrdinalIgnoreCase)) continue;
                return property.Value.ValueKind == JsonValueKind.True
                    || (property.Value.ValueKind == JsonValueKind.String
                        && bool.TryParse(property.Value.GetString(), out var flag)
                        && flag);
            }

            return false;
        }

        private static string FirstNonEmpty(params string?[] values)
            => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;
    }
}
