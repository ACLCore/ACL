namespace ACLPlugins.Abstractions.Attachments
{
    /// <summary>
    /// 业务模块可声明的附件上传限制（仅能收紧，不能放宽全站安全上限）。
    /// </summary>
    public sealed record AttachmentUploadPolicy(
        IReadOnlyCollection<string>? AllowedExtensions = null,
        long? MaxBytes = null,
        int? MaxCount = null);

    /// <summary>
    /// 业务模块附件上传策略提供者。
    /// <see cref="OwnerPattern"/> 支持精确匹配 "模块:实体"（如 "QMS:QmsNcr"）或模块级默认 "模块:*"（如 "QMS:*"）。
    /// </summary>
    public interface IAttachmentPolicyProvider
    {
        string OwnerPattern { get; }
        AttachmentUploadPolicy GetPolicy();
    }
}
