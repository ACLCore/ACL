using System;
using System.Threading;
namespace ACLPlugins.Data.Security;

/// <summary>仓储内部的操作范围，异步调用隔离，退出时还原；不接受客户端权限码。</summary>
public static class OrganizationDataOperation
{
    private sealed record Frame(Type Entity, string Action, Frame? Parent);
    private static readonly AsyncLocal<Frame?> Slot = new();
    public static string ActionFor(Type entity)
    {
        for (var f = Slot.Value; f != null; f = f.Parent) if (f.Entity == entity) return f.Action;
        return "View";
    }
    public static IDisposable Enter(Type entity, string action)
    {
        var old = Slot.Value;
        Slot.Value = new Frame(entity, action, old);
        return new Exit(old);
    }
    private sealed class Exit(Frame? previous) : IDisposable
    {
        public void Dispose() => Slot.Value = previous;
    }
}
