using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using ACLPlugins.Core.Framework;
using ACLPlugins.Workflows.Abstractions;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 工作流运行实例表
    /// </summary>
    [Table("WF_INSTANCE")]
    public partial class WorkflowInstance : BaseEntity
    {
        /// <summary>
        /// 当时执行所用的蓝图行。上线换蓝图后，旧实例会改钉到历史快照，不跟当前主记录走。
        /// </summary>
        [RefId]
        [Display(Name = "流程定义Id")]
        public partial long DefinitionId { get; set; }

        [Display(Name = "流程定义")]
        public partial WorkflowDefinition? Definition { get; set; }

        [Computed]
        [Display(Name = "流程")]
        public string? DefinitionTitle => Definition?.DisplayName ?? Definition?.Name;

        [Required]
        [MaxLength(200)]
        [Display(Name = "业务关联标识")]
        public partial string CorrelationId { get; set; }

        [Display(Name = "实例状态")]
        public partial WorkflowStatus Status { get; set; }

        [Column(TypeName = "text")]
        [Display(Name = "状态数据JSON")]
        public partial string StateJson { get; set; }

        [Column(TypeName = "text")]
        [Display(Name = "挂起节点JSON")]
        public partial string BlockingJson { get; set; }

        [Column(TypeName = "text")]
        [Display(Name = "已执行节点历史JSON")]
        public partial string? ExecutedJson { get; set; }

        [Column(TypeName = "text")]
        [Display(Name = "步骤流水JSON")]
        public partial string? StepLogJson { get; set; }

        [MaxLength(2000)]
        [Display(Name = "异常信息")]
        public partial string? FaultMessage { get; set; }

        // 蓝图 JSON 每行只解析一次：三个节点列都要用节点名与连线，列表页上重复 Parse 很贵
        private string? _blueprintSource;
        private BlueprintIndex? _blueprintIndex;

        [Computed]
        [Display(Name = "上一节点")]
        public string PreviousNode => FormatPreviousNode(this);

        [Computed]
        [Display(Name = "当前节点")]
        public string CurrentNode => FormatCurrentNode(this);

        [Computed]
        [Display(Name = "下一节点")]
        public string NextNode => FormatNextNode(this);

        [Computed]
        [Display(Name = "步骤流水")]
        public string StepLogText => FormatStepLogText(this);

        [Computed]
        [Display(Name = "耗时")]
        public string DurationText => FormatDurationText(this);

        [Computed]
        [Display(Name = "结束时间")]
        public DateTime? EndedAt => FormatEndedAt(this);

        private static string FormatCurrentNode(WorkflowInstance instance)
        {
            var blockings = WorkflowInstanceRuntime.ReadBlockings(instance.BlockingJson);
            var currentIds = GetCurrentActivityIds(instance, blockings);
            if (currentIds.Count == 0) return string.Empty;

            var blueprint = ReadBlueprint(instance);
            var blockingNames = blockings
                .Where(b => !string.IsNullOrWhiteSpace(b.ActivityId))
                .GroupBy(b => b.ActivityId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().ActivityName, StringComparer.OrdinalIgnoreCase);
            return JoinNames(currentIds.Select(id =>
                ResolveName(id, blockingNames.GetValueOrDefault(id), blueprint.Names)));
        }

        private static string FormatPreviousNode(WorkflowInstance instance)
        {
            var currentIds = GetCurrentActivityIds(
                instance, WorkflowInstanceRuntime.ReadBlockings(instance.BlockingJson));
            var executed = WorkflowInstanceRuntime.ReadExecuted(instance.ExecutedJson);
            if (currentIds.Count == 0 || executed.Count == 0) return string.Empty;

            var currentSet = currentIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var blueprint = ReadBlueprint(instance);

            // 只认真正连到当前节点的前驱，否则 Fork/Join 下会取到同期执行的无关分支节点
            var predecessors = blueprint.Transitions
                .Where(t => currentSet.Contains(t.To))
                .Select(t => t.From)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var previousIds = executed
                .Where(id => predecessors.Contains(id) && !currentSet.Contains(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (previousIds.Count == 0)
            {
                // 蓝图缺连线或已损坏时，退回“最后一个已执行且不是当前节点”的节点
                var fallback = executed.LastOrDefault(id => !currentSet.Contains(id));
                return string.IsNullOrWhiteSpace(fallback)
                    ? string.Empty
                    : ResolveName(fallback, null, blueprint.Names);
            }

            return JoinNames(previousIds.Select(id => ResolveName(id, null, blueprint.Names)));
        }

        private static string FormatNextNode(WorkflowInstance instance)
        {
            var currentIds = GetCurrentActivityIds(
                instance, WorkflowInstanceRuntime.ReadBlockings(instance.BlockingJson));
            if (currentIds.Count == 0) return string.Empty;

            var currentSet = currentIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var blueprint = ReadBlueprint(instance);
            var nextIds = blueprint.Transitions
                .Where(t => currentSet.Contains(t.From))
                .Select(t => t.To)
                .Distinct(StringComparer.OrdinalIgnoreCase);
            return JoinNames(nextIds.Select(id => ResolveName(id, null, blueprint.Names)));
        }

        private static string FormatDurationText(WorkflowInstance instance)
            => WorkflowInstanceRuntime.FormatDurationText(instance.CreatedAt, instance.UpdatedAt);

        private static DateTime? FormatEndedAt(WorkflowInstance instance)
            => WorkflowInstanceRuntime.FormatEndedAt(instance.Status, instance.UpdatedAt);

        private static string FormatStepLogText(WorkflowInstance instance)
        {
            var steps = WorkflowInstanceRuntime.ReadStepLogs(instance.StepLogJson);
            if (steps.Count == 0) return string.Empty;

            var lines = new List<string>();
            foreach (var step in steps)
            {
                var name = FirstNonEmpty(step.DisplayName, step.ActivityName, "节点");
                var outcomes = string.Join(",", step.Outcomes.Where(o => !string.IsNullOrWhiteSpace(o)));
                var duration = WorkflowStepLog.FormatDuration(step.DurationMs);
                lines.Add($"#{step.Index} {name}  {WorkflowStepLog.FormatStatus(step.Status)}{(outcomes.Length == 0 ? "" : "  " + outcomes)}{(duration == null ? "" : "  " + duration)}");

                if (step.Input.Count > 0) lines.Add("入参 " + (WorkflowInstanceRuntime.WritePretty(step.Input) ?? "{}"));
                if (step.Output.Count > 0) lines.Add("出参 " + (WorkflowInstanceRuntime.WritePretty(step.Output) ?? "{}"));

                lines.Add(string.Empty);
            }

            return string.Join(Environment.NewLine, lines).Trim();
        }

        /// <summary>
        /// 挂起中：当前 = 阻塞节点；已结束：当前 = 最后执行的节点（通常是结束节点）。
        /// </summary>
        private static List<string> GetCurrentActivityIds(WorkflowInstance instance, List<BlockingActivity> blockings)
        {
            var blockingIds = blockings
                .Select(b => b.ActivityId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToList();
            if (blockingIds.Count > 0) return blockingIds;

            if (instance.Status == WorkflowStatus.Finished)
            {
                var executed = WorkflowInstanceRuntime.ReadExecuted(instance.ExecutedJson);
                if (executed.Count > 0) return [executed[^1]];
            }

            return [];
        }

        private static string ResolveName(string id, string? fallback, Dictionary<string, string> names)
        {
            if (names.TryGetValue(id, out var mapped) && !string.IsNullOrWhiteSpace(mapped))
            {
                return mapped;
            }

            return string.IsNullOrWhiteSpace(fallback) ? id : fallback;
        }

        private static string JoinNames(IEnumerable<string> names)
            => string.Join("、", names.Where(n => !string.IsNullOrWhiteSpace(n)));

        /// <summary>
        /// 取定义蓝图的节点名映射与连线表，同一行只解析一次。
        /// </summary>
        private static BlueprintIndex ReadBlueprint(WorkflowInstance instance)
        {
            var json = instance.Definition?.DefinitionJson;
            if (string.IsNullOrWhiteSpace(json)) return BlueprintIndex.Empty;

            if (instance._blueprintIndex != null && ReferenceEquals(instance._blueprintSource, json))
            {
                return instance._blueprintIndex;
            }

            var index = BlueprintIndex.Parse(json);
            instance._blueprintSource = json;
            instance._blueprintIndex = index;
            return index;
        }

        private static bool TryGetArray(JsonElement element, out JsonElement value, string name)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return value.ValueKind == JsonValueKind.Array;
                }
            }

            value = default;
            return false;
        }

        private static string? ReadString(JsonElement element, string name)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                return property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : property.Value.ToString();
            }

            return null;
        }

        private static string FirstNonEmpty(params string?[] values)
            => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;

        private readonly record struct Transition(string From, string To);

        /// <summary>
        /// 蓝图里算节点名所需的最小索引：节点 Id → 显示名，以及连线的起止。
        /// 蓝图类型 <c>WorkflowBlueprint</c> 在业务插件程序集里，这里引用不到，只能按 JSON 取最小字段。
        /// </summary>
        private sealed class BlueprintIndex
        {
            public static readonly BlueprintIndex Empty = new();

            public Dictionary<string, string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);

            public List<Transition> Transitions { get; } = [];

            public static BlueprintIndex Parse(string json)
            {
                var index = new BlueprintIndex();
                try
                {
                    using var doc = JsonDocument.Parse(json);

                    if (TryGetArray(doc.RootElement, out var activities, "Activities"))
                    {
                        foreach (var activity in activities.EnumerateArray())
                        {
                            var id = ReadString(activity, "ActivityId");
                            if (string.IsNullOrWhiteSpace(id)) continue;
                            index.Names[id] = FirstNonEmpty(
                                ReadString(activity, "DisplayName"), ReadString(activity, "Name"), id);
                        }
                    }

                    if (TryGetArray(doc.RootElement, out var transitions, "Transitions"))
                    {
                        foreach (var transition in transitions.EnumerateArray())
                        {
                            var from = ReadString(transition, "SourceActivityId");
                            var to = ReadString(transition, "DestinationActivityId");
                            if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to)) continue;
                            index.Transitions.Add(new Transition(from, to));
                        }
                    }
                }
                catch (JsonException)
                {
                    // 蓝图损坏时退回 BlockingJson / 节点 Id
                }

                return index;
            }
        }
    }
}
