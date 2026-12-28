using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Flatbed.App;

/// <summary>Asks before something that can't be undone. Closing the window counts as "no".</summary>
public sealed class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, string confirm, string keep)
    {
        Title = title;
        Width = 400;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var no = new Button { Content = keep, IsCancel = true, IsDefault = true };
        var yes = new Button { Content = confirm };
        no.Click += (_, _) => Close(false);
        yes.Click += (_, _) => Close(true);
        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 20,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { yes, no } },
            },
        };
    }
}
