namespace ACLPlugins.Host.Services;

public class SidebarStateService
{
    public bool IsSubmenuCollapsed { get; private set; } = false;

    public event Action? OnChange;

    public void ToggleSubmenuCollapse()
    {
        IsSubmenuCollapsed = !IsSubmenuCollapsed;
        OnChange?.Invoke();
    }

    public void SetSubmenuCollapsed(bool collapsed)
    {
        if (IsSubmenuCollapsed != collapsed)
        {
            IsSubmenuCollapsed = collapsed;
            OnChange?.Invoke();
        }
    }
}
