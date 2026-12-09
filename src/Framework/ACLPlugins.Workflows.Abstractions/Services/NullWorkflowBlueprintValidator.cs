using ACLPlugins.Workflows.Models;

namespace ACLPlugins.Workflows.Services;

/// <summary>
/// 工作流插件未加载时的默认空实现（静默降级，不中断宿主）
/// </summary>
public sealed class NullWorkflowBlueprintValidator : IWorkflowBlueprintValidator
{
    public WorkflowValidationResult Validate(string? blueprintJson) => WorkflowValidationResult.Success();
    public WorkflowValidationResult Validate(WorkflowBlueprint blueprint) => WorkflowValidationResult.Success();
}
