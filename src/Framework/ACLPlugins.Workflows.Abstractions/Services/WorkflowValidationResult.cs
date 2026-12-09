namespace ACLPlugins.Workflows.Services;

/// <summary>
/// 工作流蓝图校验结果
/// </summary>
public sealed class WorkflowValidationResult
{
    public bool IsValid => Errors.Count == 0;

    public List<string> Errors { get; } = [];

    public static WorkflowValidationResult Success() => new();

    public static WorkflowValidationResult Failed(params string[] errors)
    {
        var res = new WorkflowValidationResult();
        res.Errors.AddRange(errors);
        return res;
    }

    public void AddError(string error)
    {
        if (!string.IsNullOrWhiteSpace(error))
        {
            Errors.Add(error);
        }
    }
}
