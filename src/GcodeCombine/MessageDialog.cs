using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace GcodeCombine;

/// <summary>
/// Simple modal message box (Avalonia has no built-in one).
/// </summary>
public sealed class MessageDialog : Window
{
    private MessageDialog(string title, string message, bool yesNo)
    {
        Title = title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var text = new SelectableTextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };

        if (yesNo)
        {
            buttons.Children.Add(MakeButton("Yes", true, isDefault: true));
            buttons.Children.Add(MakeButton("No", false, isCancel: true));
        }
        else
        {
            buttons.Children.Add(MakeButton("OK", true, isDefault: true, isCancel: true));
        }

        var panel = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 16
        };
        panel.Children.Add(text);
        panel.Children.Add(buttons);

        Content = panel;
    }

    private Button MakeButton(string label, bool result, bool isDefault = false, bool isCancel = false)
    {
        var button = new Button
        {
            Content = label,
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsDefault = isDefault,
            IsCancel = isCancel
        };
        button.Click += (_, _) => Close(result);
        return button;
    }

    /// <summary>
    /// Shows the message over <paramref name="owner"/>. Returns true for OK/Yes, false for No or closing the window.
    /// </summary>
    public static Task<bool> ShowAsync(Window owner, string title, string message, bool yesNo = false) =>
        new MessageDialog(title, message, yesNo).ShowDialog<bool>(owner);
}
