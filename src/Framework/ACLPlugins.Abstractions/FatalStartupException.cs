namespace ACLPlugins.Abstractions
{
    /// <summary>
    /// 模块启动时遇到"不修就没法用"的配置错误时抛出。ShellHost 不吞这个异常，Host 直接启动失败，
    /// 错误信息要写明哪项配置有问题、怎么改。一般的启动异常仍然只记日志。
    /// </summary>
    public sealed class FatalStartupException : Exception
    {
        public FatalStartupException(string message) : base(message) { }
    }
}
