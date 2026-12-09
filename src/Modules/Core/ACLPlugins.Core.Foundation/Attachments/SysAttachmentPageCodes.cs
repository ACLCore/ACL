namespace ACLPlugins.Core.Foundation.Attachments
{
    public static class SysAttachmentPageCodes
    {
        public const string PageCode = "sys.attachments";
        public const string StorageKey = "Storage";

        public static string ProviderStorageKey(string providerKey) => $"{StorageKey}.{providerKey}";

        public static bool IsStorageConfigKey(string? configKey)
            => !string.IsNullOrWhiteSpace(configKey)
               && (string.Equals(configKey, StorageKey, StringComparison.OrdinalIgnoreCase)
                   || configKey.StartsWith(StorageKey + ".", StringComparison.OrdinalIgnoreCase));
    }
}
