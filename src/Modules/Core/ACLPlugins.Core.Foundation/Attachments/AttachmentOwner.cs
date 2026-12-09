using System.Text.RegularExpressions;

namespace ACLPlugins.Core.Foundation.Attachments
{
    public static class AttachmentOwner
    {
        private static readonly Regex TypePattern = new(@"^(?:[A-Za-z][A-Za-z0-9._]{0,127}:)?[A-Za-z][A-Za-z0-9]{0,63}$", RegexOptions.CultureInvariant);

        public static bool TryNormalize(string? ownerType, string? ownerId, out string type, out long id, out string error)
        {
            type = (ownerType ?? string.Empty).Trim();
            id = 0;
            error = string.Empty;
            if (!TypePattern.IsMatch(type))
            {
                error = "宿主实体名无效。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(ownerId) || !long.TryParse(ownerId, out id) || id == 0)
            {
                error = "请先选择一条记录。";
                return false;
            }

            return true;
        }

        /// <summary>
        /// 用户上传的文件名。只去掉目录，不改字符、不截断。
        /// </summary>
        public static bool TryReadOriginalFileName(string? fileName, out string name, out string error)
        {
            // 旧版 IE / Edge 会上传完整 Windows 路径；Linux 上 Path.GetFileName 不认 \，先统一成 /。
            name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/')).Trim();
            error = string.Empty;
            if (string.IsNullOrEmpty(name) || name is "." or "..")
            {
                error = "文件名无效。";
                return false;
            }

            if (name.Length > 260)
            {
                error = "文件名不能超过 260 个字符。";
                return false;
            }

            return true;
        }

        private static readonly char[] InvalidFileNameChars =
            "<>:\"/\\|?*".ToCharArray()
                .Concat(Enumerable.Range(0, 32).Select(i => (char)i))
                .ToArray();

        /// <summary>存储键里的那一段。只保证能当路径，不作为显示名。</summary>
        public static string SafeFileName(string originalFileName)
        {
            var name = originalFileName;
            // 固定用 Windows 的非法字符集：Linux 的 Path.GetInvalidFileNameChars() 只有 / 和 \0，
            // 同一个文件名在两种系统上会得到不同的存储键，拷到 Windows 也可能无法落盘。
            foreach (var c in InvalidFileNameChars)
                name = name.Replace(c, '_');
            if (name.Length <= 200)
                return name;
            var ext = Path.GetExtension(name);
            if (ext.Length >= 200)
                ext = "";
            var baseName = Path.GetFileNameWithoutExtension(name);
            var maxBase = 200 - ext.Length;
            return baseName[..Math.Min(baseName.Length, maxBase)] + ext;
        }

        public static string NewStorageKey(string ownerType, long ownerId, long attachmentId, string originalFileName)
            => $"{EntityOf(ownerType)}/{ownerId}/{attachmentId}_{SafeFileName(originalFileName)}";

        /// <summary>"模块:实体" 里的实体部分；无模块前缀时原样返回。</summary>
        public static string EntityOf(string ownerType)
        {
            var i = ownerType.LastIndexOf(':');
            return i < 0 ? ownerType : ownerType[(i + 1)..];
        }

        /// <summary>"模块:实体" 里的模块部分；无前缀（旧数据）返回 null。</summary>
        public static string? ModuleOf(string ownerType)
        {
            var i = ownerType.LastIndexOf(':');
            return i <= 0 ? null : ownerType[..i];
        }

        // 只有这些类型按原 Content-Type 返回、允许 inline；其余一律 octet-stream + 下载，
        // 防止上传 html/svg/js 后在同源下被当页面执行（存储型 XSS）。
        private static readonly Dictionary<string, string> SafeInlineTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = "image/png",
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".gif"] = "image/gif",
            [".webp"] = "image/webp",
            [".bmp"] = "image/bmp",
            [".pdf"] = "application/pdf",
        };

        /// <summary>按文件扩展名决定服务端 Content-Type，不信任客户端上报的类型。</summary>
        public static string ContentTypeFor(string fileName)
            => SafeInlineTypes.TryGetValue(Path.GetExtension(fileName ?? string.Empty), out var type)
                ? type
                : "application/octet-stream";

        public static bool CanInline(string fileName) => ContentTypeFor(fileName) != "application/octet-stream";
    }
}
