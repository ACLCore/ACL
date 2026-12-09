using System;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Json;
using ACLPlugins.Abstractions.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Runtime.Errors
{
    public sealed class AclPipelineExceptionMiddleware(RequestDelegate next, ILogger<AclPipelineExceptionMiddleware> logger)
    {
        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await next(context);
            }
            catch (Exception ex) when (ApiRoutes.IsApiRequest(context) && !context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
            {
                var mapper = context.RequestServices.GetRequiredService<IClientErrorMapper>();
                var response = mapper.Map(ex, new ClientErrorContext("Pipeline", context.Request.Path.Value), logger);
                context.Response.Clear();
                await ApiErrorWriter.WriteAsync(context, response, AclJsonDefaults.Options);
            }
        }
    }
}
