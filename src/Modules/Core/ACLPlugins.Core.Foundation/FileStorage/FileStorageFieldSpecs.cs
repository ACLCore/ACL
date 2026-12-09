using ACLPlugins.Core.Foundation.Attachments;
using ACLPlugins.Core.PageConfig;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    public static class FileStorageFieldSpecs
    {
        public static void Decorate(IList<PageConfigDefinition> definitions)
        {
            var def = definitions.FirstOrDefault(d =>
                string.Equals(d.ConfigKey, SysAttachmentPageCodes.StorageKey, StringComparison.OrdinalIgnoreCase));
            if (def == null)
                return;

            def.FieldSpecs = FileStorageFieldCatalog.Build(BuiltinFileStorageProviders.All);
        }
    }
}
