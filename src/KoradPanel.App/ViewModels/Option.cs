using CommunityToolkit.Mvvm.ComponentModel;
using KoradPanel.App.Services;

namespace KoradPanel.App.ViewModels;

/// <summary>Combo box entry whose label is a localisation key (or a literal) and follows language changes.
/// Rendered by the application-wide DataTemplate for <see cref="OptionBase"/>.</summary>
public abstract class OptionBase : ObservableObject
{
    private readonly string? _key;
    private readonly string? _literal;

    protected OptionBase(string? key, string? literal)
    {
        _key = key;
        _literal = literal;
        if (_key is not null)
            Loc.LanguageChanged += (_, _) => OnPropertyChanged(nameof(Name));
    }

    public string Name => _key is not null ? Loc.T(_key) : _literal ?? "";

    public override string ToString() => Name;
}

public sealed class Option<T> : OptionBase
{
    private Option(T value, string? key, string? literal) : base(key, literal) => Value = value;

    public T Value { get; }

    /// <summary>Label from the language dictionary.</summary>
    public static Option<T> Localized(T value, string key) => new(value, key, null);

    /// <summary>Fixed label (same in every language).</summary>
    public static Option<T> Literal(T value, string text) => new(value, null, text);
}
