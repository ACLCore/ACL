using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Runtime.Errors
{
    public static class ErrorStatusTable
    {
        public static int For(string? code) => code switch
        {
            KnownErrorCodes.InvalidRequest => 400,
            KnownErrorCodes.Unauthenticated => 401,
            KnownErrorCodes.Forbidden => 403,
            KnownErrorCodes.NotFound => 404,
            KnownErrorCodes.Conflict => 409,
            KnownErrorCodes.DuplicateData => 409,
            KnownErrorCodes.ConstraintViolation => 400,
            KnownErrorCodes.QueryTimeout => 503,
            KnownErrorCodes.ServiceUnavailable => 503,
            _ => 500,
        };
    }
}
