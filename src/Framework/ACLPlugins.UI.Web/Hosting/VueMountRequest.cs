namespace ACLPlugins.Core.Hosting;

/// <summary>一次 Vue 挂载意图：容器、脚本、身份、props。</summary>
public sealed class VueMountRequest
{
    public VueMountRequest(string containerId, string scriptUrl, string identity, object? props)
    {
        if (string.IsNullOrWhiteSpace(containerId))
            throw new ArgumentException("容器 id 不能为空。", nameof(containerId));
        if (string.IsNullOrWhiteSpace(scriptUrl))
            throw new ArgumentException("脚本地址不能为空。", nameof(scriptUrl));
        if (string.IsNullOrWhiteSpace(identity))
            throw new ArgumentException("挂载身份不能为空。", nameof(identity));

        ContainerId = containerId;
        ScriptUrl = scriptUrl;
        Identity = identity;
        Props = props;
    }

    public string ContainerId { get; }
    public string ScriptUrl { get; }

    /// <summary>身份变了才同步到浏览器；同一身份重复 Apply 是 no-op。</summary>
    public string Identity { get; }

    public object? Props { get; }
}
