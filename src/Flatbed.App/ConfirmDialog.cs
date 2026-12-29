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
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // The safe choice is the default and the one that stands out.
        var no = new Button { Content = keep, IsCancel = true, IsDefault = true, MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
        no.Classes.Add("accent");
        var yes = new Button { Content = confirm, MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
        no.Click += (_, _) => Close(false);
        yes.Click += (_, _) => Close(true);
        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 24,
            Children =
            {
                new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                    },
                },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { yes, no } },
            },
        };
    }
}
