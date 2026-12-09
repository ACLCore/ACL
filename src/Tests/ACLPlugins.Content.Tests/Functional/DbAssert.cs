using System.Data.Common;

namespace ACLPlugins.Content.Tests.Functional;

/// <summary>
/// Shared DB assertion helpers for Content.Tests (isolation cases may reuse these).
/// </summary>
public static class DbAssert
{
    /// <summary>
    /// Asserts that <paramref name="action"/> throws, and that some exception in the
    /// thrown exception's chain (itself or any <see cref="Exception.InnerException"/>)
    /// is a <see cref="DbException"/>. SqlSugar wraps driver errors differently per database.
    /// </summary>
    public static void AssertDbConstraintViolation(Action action)
    {
        var ex = Assert.ThrowsAny<Exception>(action);
        Assert.True(
            HasDbException(ex),
            $"期望异常链上有 System.Data.Common.DbException（唯一约束等），实际: {Describe(ex)}");
    }

    public static bool HasDbException(Exception? ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is DbException)
                return true;
        }

        return false;
    }

    private static string Describe(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e != null; e = e.InnerException)
            parts.Add(e.GetType().FullName ?? e.GetType().Name);
        return string.Join(" -> ", parts);
    }
}
