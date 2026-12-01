using Avalonia.Controls;
using Avalonia.Interactivity;

namespace KoradPanel.App.Views;

/// <summary>A dialog button: text, result returned when clicked, accent (default) / cancel role.</summary>
public sealed record DialogButton(string Text, string Result, bool IsDefault = false, bool IsCancel = false);

/// <summary>Simple modal message box (Avalonia has none built in).</summary>
public partial class MessageDialog : Window
{
    private string? _result;

    public MessageDialog() => InitializeComponent();

    /// <summary>Shows the dialog; returns the clicked button's result, or the cancel button's result
    /// (null if there is none) when the window is closed with the title bar.</summary>
    public static async Task<string?> ShowAsync(Window owner, string title, string message, params DialogButton[] buttons)
    {
        var dlg = new MessageDialog { Title = title };
        dlg.MessageText.Text = message;
        foreach (var b in buttons)
        {
            var button = new Button
            {
                Content = b.Text,
                MinWidth = 100,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                IsDefault = b.IsDefault,
                IsCancel = b.IsCancel,
            };
            if (b.IsDefault) button.Classes.Add("accent");
            button.Click += (_, _) => { dlg._result = b.Result; dlg.Close(); };
            dlg.ButtonsPanel.Children.Add(button);
        }
        await dlg.ShowDialog(owner);
        return dlg._result ?? buttons.FirstOrDefault(b => b.IsCancel)?.Result;
    }
}
