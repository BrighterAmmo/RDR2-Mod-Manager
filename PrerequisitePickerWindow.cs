using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Rdr2ModManager.Models;
using Rdr2ModManager.Services;

namespace Rdr2ModManager;

internal static class PrerequisitePickerWindow
{
    public static List<string>? Pick(Window? owner, string title, string message,
        IReadOnlyList<ModItem> candidates, ISet<string> selected)
    {
        var window = new Window
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            MaxHeight = 640,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            Background = Brush("Bg", Brushes.White),
            FontFamily = (Application.Current.TryFindResource("UiFont") as FontFamily) ?? new FontFamily("Microsoft YaHei UI")
        };

        var root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var titleText = new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("Text", Brushes.Black)
        };
        Grid.SetRow(titleText, 0);
        root.Children.Add(titleText);

        var messageText = new TextBlock
        {
            Text = message,
            FontSize = 11.5,
            Foreground = Brush("TextMuted", Brushes.Gray),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 10)
        };
        Grid.SetRow(messageText, 1);
        root.Children.Add(messageText);

        var boxes = new List<(string Id, CheckBox Box)>();
        var listPanel = new StackPanel();
        var ordered = candidates
            .OrderBy(m => m.Kind == ModKind.Lml ? 0 : 1)
            .ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase);
        foreach (var mod in ordered)
        {
            var box = new CheckBox
            {
                Margin = new Thickness(0, 3, 0, 3),
                IsChecked = selected.Contains(mod.Id)
            };
            var label = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 0) };
            label.Children.Add(new TextBlock
            {
                Text = mod.Name,
                FontSize = 12,
                Foreground = Brush("Text", Brushes.Black),
                VerticalAlignment = VerticalAlignment.Center
            });
            label.Children.Add(new TextBlock
            {
                Text = "  ·  " + mod.TypeLabel,
                FontSize = 10,
                Foreground = Brush("TextDim", Brushes.Gray),
                VerticalAlignment = VerticalAlignment.Center
            });
            box.Content = label;
            listPanel.Children.Add(box);
            boxes.Add((mod.Id, box));
        }

        if (boxes.Count == 0)
            listPanel.Children.Add(new TextBlock
            {
                Text = Loc.T("没有其他模组可作为前置。"),
                FontSize = 11.5,
                Foreground = Brush("TextDim", Brushes.Gray)
            });

        var scroll = new ScrollViewer
        {
            Content = listPanel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 420,
            Margin = new Thickness(0, 0, 0, 10)
        };
        Grid.SetRow(scroll, 2);
        root.Children.Add(scroll);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var cancel = ThemedButton(Loc.T("取消"), "SecondaryButton", false);
        var ok = ThemedButton(Loc.T("确定"), "PrimaryButton", true);
        ok.IsEnabled = boxes.Count > 0;
        cancel.Click += (_, _) => { window.DialogResult = false; };
        ok.Click += (_, _) => { window.DialogResult = true; };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        Grid.SetRow(buttons, 3);
        root.Children.Add(buttons);

        window.Content = root;
        return window.ShowDialog() == true
            ? boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Id).ToList()
            : null;
    }

    private static Button ThemedButton(string text, string styleKey, bool isDefault)
    {
        var button = new Button
        {
            Content = text,
            MinWidth = 92,
            Height = 34,
            Margin = new Thickness(8, 0, 0, 0),
            IsDefault = isDefault
        };
        if (Application.Current.TryFindResource(styleKey) is Style style)
            button.Style = style;
        return button;
    }

    private static Brush Brush(string key, Brush fallback) =>
        Application.Current.TryFindResource(key) as Brush ?? fallback;
}
