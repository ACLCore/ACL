using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace ACLPlugins.Abstractions.Routing
{
    public static class ApiErrorWriter
    {
        public static async Task WriteAsync(HttpContext http, ApiResponse response, JsonSerializerOptions options)
        {
            http.Response.StatusCode = response.Error?.HttpStatus ?? StatusCodes.Status500InternalServerError;
            http.Response.ContentType = "application/json; charset=utf-8";
            await JsonSerializer.SerializeAsync(http.Response.Body, response, response.GetType(), options);
        }

        /// <summary>按 Code 生成失败并写出（未登录 / 无权限 / 不存在 / 暂不可用）。</summary>
        public static Task WriteAsync(HttpContext http, IClientErrorMapper mapper, string message, string code, JsonSerializerOptions options)
            => WriteAsync(http, mapper.Failure(message, code), options);
    }
}
