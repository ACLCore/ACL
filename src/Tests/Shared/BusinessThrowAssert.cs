using System.Reflection;

namespace ACLPlugins.Tests;

internal static class BusinessThrowAssert
{
    public static Exception Throws(Action act, string typeName, string code)
    {
        var ex = Xunit.Assert.ThrowsAny<Exception>(act);
        Is(ex, typeName, code);
        return ex;
    }

    public static async Task<Exception> ThrowsAsync(Func<Task> act, string typeName, string code)
    {
        var ex = await Xunit.Assert.ThrowsAnyAsync<Exception>(act);
        Is(ex, typeName, code);
        return ex;
    }

    public static void Is(Exception ex, string typeName, string code)
    {
        while (ex is TargetInvocationException or AggregateException && ex.InnerException != null)
            ex = ex.InnerException;
        Xunit.Assert.Equal(typeName, ex.GetType().Name);
        Xunit.Assert.Equal(code, ex.GetType().GetProperty("Code")?.GetValue(ex) as string);
    }
}
