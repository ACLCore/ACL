namespace ACLPlugins.Core.Foundation.FileStorage
{
    /// <summary>
    /// 核心底座仅内置本地存储，云存储与 FTP 由独立插件按需注册。
    /// </summary>
    public static class BuiltinFileStorageProviders
    {
        public static IReadOnlyList<IFileStorageProvider> All { get; } =
        [
            new LocalFileStorageProvider()
        ];
    }
}
