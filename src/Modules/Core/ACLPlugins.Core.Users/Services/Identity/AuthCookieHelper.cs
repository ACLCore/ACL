using ACLPlugins.Abstractions.Security;
using Microsoft.AspNetCore.Http;

namespace ACLPlugins.Core.Users.Services.Identity
{
    public static class AuthCookieHelper
    {
        public static void SetAccessToken(HttpContext httpContext, string token)
        {
            httpContext.Response.Cookies.Append(
                JwtAuthDefaults.AccessTokenCookieName,
                token,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = httpContext.Request.IsHttps,
                    SameSite = SameSiteMode.Lax,
                    Path = "/",
                    MaxAge = TimeSpan.FromHours(12)
                });
        }

        public static void ClearAccessToken(HttpContext? httpContext)
        {
            if (httpContext == null) return;
            httpContext.Response.Cookies.Delete(JwtAuthDefaults.AccessTokenCookieName);
        }
    }
}
