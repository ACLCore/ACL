using System.ComponentModel.DataAnnotations;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 工作流实例生命周期状态
/// </summary>
public enum WorkflowStatus
{
    /// <summary>
    /// 空闲/新建未开始
    /// </summary>
    [Display(Name = "空闲")]
    Idle = 0,

    /// <summary>
    /// 正在执行中
    /// </summary>
    [Display(Name = "执行中")]
    Executing = 1,

    /// <summary>
    /// 已挂起（阻塞等待外部信号，如等待人工审批、外部事件唤醒）
    /// </summary>
    [Display(Name = "已挂起")]
    Halted = 2,

    /// <summary>
    /// 已正常结束
    /// </summary>
    [Display(Name = "执行成功")]
    Finished = 3,

    /// <summary>
    /// 执行异常失败
    /// </summary>
    [Display(Name = "执行失败")]
    Faulted = 4
}
