using Microsoft.AspNetCore.Components;

namespace ACLPlugins.Core.Components;

public enum DrawerPosition
{
    End,
    Start,
    Bottom
}

public interface IAclDrawerService
{
    event Action? Changed;

    bool IsOpen { get; }

    string Title { get; }

    DrawerPosition Position { get; }

    RenderFragment? Body { get; }

    Task ShowAsync(string title, RenderFragment body, DrawerPosition position = DrawerPosition.End);

    void Close();
}
