namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 挂起阻断中的活动节点标识
/// </summary>
public sealed class BlockingActivity
{
    public string ActivityId { get; set; } = string.Empty;
    public string ActivityName { get; set; } = string.Empty;
    public DateTime? BlockedAt { get; set; } = DateTime.UtcNow;

    public BlockingActivity() { }

    public BlockingActivity(string activityId, string activityName)
    {
        ActivityId = activityId;
        ActivityName = activityName;
        BlockedAt = DateTime.UtcNow;
    }
}
