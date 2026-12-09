using System.ComponentModel.DataAnnotations;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    public sealed class FileStorageOptions
    {
        public const string SectionName = "FileStorage";
        public const long DefaultMaxBytes = 50 * 1024 * 1024;
        public const string DefaultLocalRoot = "App_Data/attachments";

        [Display(Name = "存储提供者（Local / Azure / S3 / MinIO）")]
        public string Provider { get; set; } = "Local";

        [Display(Name = "单文件上限(字节)")]
        public long MaxBytes { get; set; } = DefaultMaxBytes;

        [Display(Name = "允许上传后缀（逗号分隔，留空不限）")]
        public string? AllowedExtensions { get; set; }

        [Display(Name = "限时访问链接有效期(秒)")]
        public int SignedUrlTtlSeconds { get; set; } = 300;

        [Display(Name = "本地目录")]
        public string? LocalRoot { get; set; } = DefaultLocalRoot;

        [Display(Name = "Azure 连接串")]
        public string? AzureConnectionString { get; set; }

        [Display(Name = "Azure 容器")]
        public string? AzureContainer { get; set; }

        [Display(Name = "Azure 对象前缀")]
        public string? AzureBasePath { get; set; }

        [Display(Name = "S3/MinIO 服务地址")]
        public string? S3ServiceUrl { get; set; }

        [Display(Name = "S3 区域")]
        public string? S3Region { get; set; }

        [Display(Name = "S3 桶")]
        public string? S3Bucket { get; set; }

        [Display(Name = "AccessKey")]
        public string? S3AccessKey { get; set; }

        [Display(Name = "SecretKey")]
        public string? S3SecretKey { get; set; }

        [Display(Name = "Path-Style（MinIO 勾选）")]
        public bool S3ForcePathStyle { get; set; }

        [Display(Name = "S3 对象前缀")]
        public string? S3BasePath { get; set; }
    }
}
