using ACLPlugins.Workflows.Models;

namespace ACLPlugins.Workflows.Services;

/// <summary>
/// 工作流蓝图校验契约（共用于保存流程与导入外部蓝图文件）
/// </summary>
public interface IWorkflowBlueprintValidator
{
    /// <summary>
    /// 校验原始蓝图 JSON 字符串（包含 JSON 格式解析与 5 项服务端强规则校验）
    /// </summary>
    WorkflowValidationResult Validate(string? blueprintJson);

    /// <summary>
    /// 校验已反序列化的蓝图模型
    /// </summary>
    WorkflowValidationResult Validate(WorkflowBlueprint blueprint);
}
