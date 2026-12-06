using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Rdr2ModManager.Services;

namespace Rdr2ModManager;

public partial class DialogWindow : Window
{
    public int Choice { get; private set; } = -1;

    private DialogWindow(string title, string message, bool showInput)
    {
        InitializeComponent();
        Title = Loc.T(title);
        TitleText.Text = Loc.T(title);
        MessageText.Text = Loc.T(message);
        if (showInput) InputWrap.Visibility = Visibility.Visible;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) CloseWith(-1);
        };
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch (InvalidOperationException) { }
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => CloseWith(-1);

    private void CloseWith(int choice)
    {
        Choice = choice;
        try { DialogResult = true; } catch { Close(); }
    }

    private void AddButton(string text, string styleKey, int choice, bool isDefault)
    {
        var button = new Button
        {
            Content = Loc.T(text),
            Margin = new Thickness(8, 0, 0, 0),
            MinWidth = 92,
            IsDefault = isDefault
        };
        if (Application.Current.TryFindResource(styleKey) is Style style)
            button.Style = style;
        button.Click += (_, _) => CloseWith(choice);
        ButtonsPanel.Children.Add(button);
    }

    private void BuildButtons(params (string Text, string Style, int Choice, bool IsDefault)[] buttons)
    {
        foreach (var item in buttons)
            AddButton(item.Text, item.Style, item.Choice, item.IsDefault);
    }

    private static Window? CurrentOwner => Application.Current.MainWindow;

    public static void Info(Window? owner, string title, string message)
    {
        var dialog = new DialogWindow(title, message, false);
        dialog.Owner = owner ?? CurrentOwner;
        if (dialog.Owner == null) dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.BuildButtons(("确定", "PrimaryButton", 1, true));
        dialog.ShowDialog();
    }

    public static bool Confirm(Window? owner, string title, string message,
        string okText = "确定", bool danger = false, string cancelText = "取消")
    {
        var dialog = new DialogWindow(title, message, false);
        dialog.Owner = owner ?? CurrentOwner;
        if (dialog.Owner == null) dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.BuildButtons(
            (cancelText, "SecondaryButton", 0, false),
            (okText, danger ? "DangerButton" : "PrimaryButton", 1, true));
        dialog.ShowDialog();
        return dialog.Choice == 1;
    }

    public static int Choose(Window? owner, string title, string message, params string[] options)
    {
        var dialog = new DialogWindow(title, message, false);
        dialog.Owner = owner ?? CurrentOwner;
        if (dialog.Owner == null) dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var buttons = new List<(string, string, int, bool)>();
        for (var i = 0; i < options.Length; i++)
        {
            var isPrimary = i == 0;
            buttons.Add((options[i], isPrimary ? "PrimaryButton" : "SecondaryButton", i, isPrimary));
        }
        dialog.BuildButtons(buttons.ToArray());
        dialog.ShowDialog();
        return dialog.Choice;
    }

    public static string? Prompt(Window? owner, string title, string message, string initialText = "")
    {
        var dialog = new DialogWindow(title, message, true);
        dialog.Owner = owner ?? CurrentOwner;
        if (dialog.Owner == null) dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.InputBox.Text = initialText;
        dialog.BuildButtons(
            ("取消", "SecondaryButton", 0, false),
            ("确定", "PrimaryButton", 1, true));
        dialog.Loaded += (_, _) =>
        {
            dialog.InputBox.Focus();
            dialog.InputBox.SelectAll();
        };
        dialog.ShowDialog();
        return dialog.Choice == 1 ? dialog.InputBox.Text.Trim() : null;
    }
}
