using System.ComponentModel.DataAnnotations;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 一步执行的结果。落库仍是字符串名，文案走 <see cref="DisplayAttribute"/>。
/// </summary>
public enum WorkflowStepStatus
{
    [Display(Name = "完成")]
    Completed = 0,

    [Display(Name = "失败")]
    Faulted = 1,

    [Display(Name = "挂起")]
    Halted = 2,

    [Display(Name = "跳过")]
    Skipped = 3,

    [Display(Name = "等待")]
    Waiting = 4
}
