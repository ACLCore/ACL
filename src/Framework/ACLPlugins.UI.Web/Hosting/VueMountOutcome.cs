namespace ACLPlugins.Core.Hosting;

/// <summary>一次 <see cref="VueMountSession.ApplyAsync"/> 的会话结果。</summary>
public enum VueMountOutcome
{
    /// <summary>身份未变，无需碰 JS。</summary>
    Unchanged,

    /// <summary>已加载（或重载）Vue 应用。</summary>
    Loaded,

    /// <summary>同一容器上只更新了 props。</summary>
    PropsUpdated,

    /// <summary>页面会话/组件生命周期结束，状态未提交，允许下次再试。</summary>
    Aborted
}
