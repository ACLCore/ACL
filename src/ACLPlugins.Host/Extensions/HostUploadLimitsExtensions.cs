using Microsoft.AspNetCore.Http.Features;

namespace ACLPlugins.Host.Extensions
{
    public static class HostUploadLimitsExtensions
    {
        private const long MinHardMaxUploadBytes = 200L * 1024 * 1024;
        private const long MultipartOverheadBytes = 10L * 1024 * 1024;

        /// <summary>
        /// 统一配置 Kestrel 与 FormOptions 的上传硬上限（默认保底 200 MB，预留 10 MB 表单头部冗余）。
        /// </summary>
        public static WebApplicationBuilder ConfigureFileUploadLimits(this WebApplicationBuilder builder)
        {
            var configuredHardMax = builder.Configuration.GetValue<long?>("FileStorage:HardMaxBytes") ?? 0;
            var configuredBusinessMax = builder.Configuration.GetValue<long?>("FileStorage:MaxBytes") ?? 0;
            var transportLimit = Math.Max(MinHardMaxUploadBytes, Math.Max(configuredHardMax, configuredBusinessMax))
                + MultipartOverheadBytes;

            builder.WebHost.ConfigureKestrel(options =>
            {
                options.Limits.MaxRequestBodySize = transportLimit;
            });
            builder.Services.Configure<FormOptions>(options =>
            {
                options.MultipartBodyLengthLimit = transportLimit;
            });

            return builder;
        }
    }
}
