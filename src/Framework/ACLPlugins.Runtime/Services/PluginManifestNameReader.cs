using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ACLPlugins.Runtime.Services
{
    /// <summary>
    /// 从插件 DLL 的程序集特性里读清单显示名，不把程序集加载进宿主。
    /// 停用的插件不进 ALC，管理页和切换记录仍要用清单上的名字，而不是目录名。
    /// </summary>
    public static class PluginManifestNameReader
    {
        public static string? TryRead(string dllPath)
        {
            if (string.IsNullOrWhiteSpace(dllPath) || !File.Exists(dllPath)) return null;

            try
            {
                using var stream = new FileStream(dllPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var pe = new PEReader(stream, PEStreamOptions.LeaveOpen);
                if (!pe.HasMetadata) return null;

                var reader = pe.GetMetadataReader();
                foreach (var handle in reader.GetAssemblyDefinition().GetCustomAttributes())
                {
                    var attr = reader.GetCustomAttribute(handle);
                    if (!IsManifestAttribute(reader, attr.Constructor)) continue;

                    var decoded = attr.DecodeValue(BlobTypeProvider.Instance);
                    foreach (var named in decoded.NamedArguments)
                    {
                        if (named.Name == "Name" && named.Value is string name && name.Length > 0)
                            return name;
                    }

                    if (decoded.FixedArguments.Length == 1 && decoded.FixedArguments[0].Value is string only && only.Length > 0)
                        return only;
                    if (decoded.FixedArguments.Length >= 2 && decoded.FixedArguments[1].Value is string second && second.Length > 0)
                        return second;
                }
            }
            catch (IOException)
            {
                return null;
            }
            catch (BadImageFormatException)
            {
                return null;
            }

            return null;
        }

        private static bool IsManifestAttribute(MetadataReader reader, EntityHandle constructor)
        {
            StringHandle typeName;
            if (constructor.Kind == HandleKind.MemberReference)
            {
                var parent = reader.GetMemberReference((MemberReferenceHandle)constructor).Parent;
                typeName = parent.Kind switch
                {
                    HandleKind.TypeReference => reader.GetTypeReference((TypeReferenceHandle)parent).Name,
                    HandleKind.TypeDefinition => reader.GetTypeDefinition((TypeDefinitionHandle)parent).Name,
                    _ => default
                };
            }
            else if (constructor.Kind == HandleKind.MethodDefinition)
            {
                var method = reader.GetMethodDefinition((MethodDefinitionHandle)constructor);
                typeName = reader.GetTypeDefinition(method.GetDeclaringType()).Name;
            }
            else
            {
                return false;
            }

            return !typeName.IsNil && reader.GetString(typeName) == "ManifestAttribute";
        }

        /// <summary>只为把特性 blob 解出来。显示名是字符串，不需要真正的类型对象。</summary>
        private sealed class BlobTypeProvider : ICustomAttributeTypeProvider<object>
        {
            public static readonly BlobTypeProvider Instance = new();

            public object GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode;
            public object GetSystemType() => typeof(Type);
            public object GetSZArrayType(object elementType) => elementType;
            public object GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => handle;
            public object GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => handle;
            public object GetTypeFromSerializedName(string name) => name;
            public PrimitiveTypeCode GetUnderlyingEnumType(object type) => PrimitiveTypeCode.Int32;
            public bool IsSystemType(object type) => false;
        }
    }
}
