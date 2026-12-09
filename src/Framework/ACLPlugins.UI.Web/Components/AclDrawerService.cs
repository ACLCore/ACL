using Microsoft.AspNetCore.Components;

namespace ACLPlugins.Core.Components;

public sealed class AclDrawerService : IAclDrawerService
{
    public event Action? Changed;

    public bool IsOpen { get; private set; }

    public string Title { get; private set; } = "";

    public DrawerPosition Position { get; private set; } = DrawerPosition.End;

    public RenderFragment? Body { get; private set; }

    public Task ShowAsync(string title, RenderFragment body, DrawerPosition position = DrawerPosition.End)
    {
        Title = title;
        Body = body;
        Position = position;
        IsOpen = true;
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public void Close()
    {
        if (!IsOpen)
            return;

        IsOpen = false;
        Body = null;
        Title = "";
        Changed?.Invoke();
    }
}
