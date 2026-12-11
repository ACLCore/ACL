using System.Security.Claims;
using System.Text;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Runtime.Errors;
using ACLPlugins.Runtime.Routing.Extensions;
using ACLPlugins.Runtime.Routing.Middlewares;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ACLPlugins.PluginLoad.Tests;

public class PluginRoutingBodyStreamingTests
{
    [ApiRoute(BasePath = "/api/body-test", Name = "BodyTest")]
    public sealed class SampleBodyEndpoint : ApiEndpoint
    {
        public sealed record EchoPayload(string Title);

        [ApiFunction(Route = "/upload", Method = "POST", CheckPermission = false)]
        public ApiResponse<bool> Upload()
            => Ok(HttpContext?.Request.Body != null);

        [ApiFunction(Route = "/json", Method = "POST", CheckPermission = false)]
        public ApiResponse<string> PostJson(EchoPayload payload)
            => Ok(payload.Title);
    }

    private sealed class CountingStream(long totalBytes) : Stream
    {
        private long _position;
        public long BytesRead { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => totalBytes;
        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var toRead = (int)Math.Min(count, totalBytes - _position);
            if (toRead <= 0) return 0;
            buffer.AsSpan(offset, toRead).Fill(0xAB);
            _position += toRead;
            BytesRead += toRead;
            return toRead;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static (ServiceProvider Provider, PluginRoutingMiddleware Middleware) BuildPipeline()
    {
        var accessor = new HttpContextAccessor();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHttpContextAccessor>(accessor);
        services.AddSingleton<IClientErrorMapper, DefaultClientErrorMapper>();
        services.AddAclPluginRouting();

        var provider = services.BuildServiceProvider();
        var router = provider.GetRequiredService<IServiceRouter>();
        foreach (var route in PluginRouteScanner.ScanAssembly(typeof(SampleBodyEndpoint).Assembly, "body-test"))
        {
            router.RegisterService(route);
        }

        var middleware = new PluginRoutingMiddleware(
            _ => Task.CompletedTask,
            NullLogger<PluginRoutingMiddleware>.Instance,
            router,
            provider.GetRequiredService<IServiceExecutor>());

        return (provider, middleware);
    }

    [Theory]
    [InlineData("multipart/form-data; boundary=----WebKitFormBoundary7MA4YWxkTrZu0gW")]
    [InlineData("application/octet-stream")]
    public async Task InvokeAsync_DoesNotBufferOrDecodeNonJsonUploadBody(string contentType)
    {
        var (provider, middleware) = BuildPipeline();
        using var _ = provider;

        const long uploadBytes = 2L * 1024 * 1024;
        var rawStream = new CountingStream(uploadBytes);
        var context = new DefaultHttpContext { RequestServices = provider };
        provider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        context.Request.Path = "/api/body-test/upload";
        context.Request.Method = "POST";
        context.Request.ContentType = contentType;
        context.Request.ContentLength = uploadBytes;
        context.Request.Body = rawStream;
        context.Response.Body = new MemoryStream();
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "Test"));

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal(0L, rawStream.BytesRead);
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("application/problem+json")]
    public async Task InvokeAsync_ReadsAndBindsJsonRequestBody(string contentType)
    {
        var (provider, middleware) = BuildPipeline();
        using var _ = provider;

        var jsonBytes = Encoding.UTF8.GetBytes("{\"title\":\"工艺参数\"}");
        var context = new DefaultHttpContext { RequestServices = provider };
        provider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        context.Request.Path = "/api/body-test/json";
        context.Request.Method = "POST";
        context.Request.ContentType = contentType;
        context.Request.ContentLength = jsonBytes.Length;
        context.Request.Body = new MemoryStream(jsonBytes);
        context.Response.Body = new MemoryStream();
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "Test"));

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body, Encoding.UTF8).ReadToEndAsync();
        Assert.Contains("工艺参数", body);
    }
}
