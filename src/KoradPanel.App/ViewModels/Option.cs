namespace KoradPanel.App.ViewModels;

/// <summary>Value + label pair for combo boxes.</summary>
public sealed record Option<T>(T Value, string Name)
{
    public override string ToString() => Name;
}
