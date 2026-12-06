using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Rdr2ModManager.Models;
using Rdr2ModManager.Services;
using Rdr2ModManager.ViewModels;

namespace Rdr2ModManager;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly List<ListBox> _columnLists = new();
    private ContextMenu? _modMenu;
    private Point _dragStart;
    private ModItem? _dragCandidate;
    private bool _isDragging;
    private bool _suppressBoardSelection;
    private DropInsertionAdorner? _dropLine;
    private ListBox? _dropLineList;
    private CategoryColumn? _columnDragCandidate;
    private Point _columnDragStart;
    private ColumnDropAdorner? _columnDropLine;
    private Border? _columnDropOwner;
    private Popup? _dragPopup;
    private DispatcherTimer? _dragFollowTimer;
    private double _dragGhostWidth;
    private double _dragGhostHeight;
    private IntPtr _hwnd;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x20;
    private const long WsExNoActivate = 0x08000000;

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    public MainWindow()
    {
        InitializeComponent();

        _vm = new MainViewModel();
        DataContext = _vm;

        var work = SystemParameters.WorkArea;
        Width = Math.Min(Math.Max(_vm.InitialWidth, MinWidth), work.Width);
        Height = Math.Min(Math.Max(_vm.InitialHeight, MinHeight), work.Height);

        _vm.SelectionRestoreRequested += ids =>
            Dispatcher.BeginInvoke(new Action(() => SelectMods(ids)));

        _vm.CategoryCreated += () =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                // 新分类追加在最后，布局完成后再滚到最右侧，保证能看到新栏。
                BoardScroll.UpdateLayout();
                BoardScroll.ScrollToHorizontalOffset(BoardScroll.ScrollableWidth);
            }), DispatcherPriority.Loaded);

        _modMenu = BuildModMenu();
        LanguageButton.ContextMenu = BuildLanguageMenu();
        UpdateThemeButton();
        UpdateLanguageButton();
        Loc.Changed += OnLanguageChanged;

        Loaded += (_, _) => _vm.Initialize();
    }

    private void LanguageButton_Click(object sender, RoutedEventArgs e)
        => LanguageButton.ContextMenu.IsOpen = true;

    private ContextMenu BuildLanguageMenu()
    {
        var menu = new ContextMenu { PlacementTarget = LanguageButton, Placement = PlacementMode.Bottom };
        foreach (var language in Loc.Languages)
        {
            var item = new MenuItem
            {
                Header = language.Name,
                IsCheckable = true,
                Tag = language.Code
            };
            item.Click += (_, _) =>
            {
                item.IsChecked = true;
                Loc.SetLanguage(language.Code);
            };
            menu.Items.Add(item);
        }
        return menu;
    }

    private void OnLanguageChanged()
    {
        _modMenu = BuildModMenu();
        foreach (var list in _columnLists) list.ContextMenu = _modMenu;
        UpdateLanguageButton();
        UpdateThemeButton();
        _vm.ApplyLanguage();
    }

    private void UpdateLanguageButton()
    {
        LanguageButton.Content = Loc.Languages.First(option => option.Code == Loc.Language).Label;
        foreach (MenuItem item in LanguageButton.ContextMenu.Items)
            item.IsChecked = (string)item.Tag == Loc.Language;
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        var next = ThemeService.Current == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        ThemeService.Apply(next);
        _vm.RefreshTheme();
        _vm.PersistTheme();
        ApplyTitleBarTheme();
        UpdateThemeButton();
    }

    private void UpdateThemeButton()
    {
        var light = ThemeService.Current == AppTheme.Light;
        ThemeButton.Content = light ? "\uE708" : "\uE706";
        ThemeButton.ToolTip = light ? Loc.T("切换到黑夜模式") : Loc.T("切换到明亮模式");
    }

    private ContextMenu BuildModMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(MenuItemFor(Loc.T("启用所选"), _vm.EnableSelectedCommand));
        menu.Items.Add(MenuItemFor(Loc.T("禁用所选"), _vm.DisableSelectedCommand));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItemFor(Loc.T("打开所在位置"), _vm.OpenSelectedFolderCommand));
        menu.Items.Add(MenuItemFor(Loc.T("加入分类…"), _vm.AddToCategoryCommand));
        menu.Items.Add(MenuItemFor(Loc.T("移出分类"), _vm.RemoveFromCategoriesCommand));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItemFor(Loc.T("设置前置依赖…"), _vm.EditPrerequisitesCommand));
        menu.Items.Add(MenuItemFor(Loc.T("卸载模组…"), _vm.UninstallSelectedCommand));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItemFor(Loc.T("刷新列表"), _vm.RefreshCommand, "F5"));
        return menu;
    }

    private static MenuItem MenuItemFor(string header, ICommand command, string? gesture = null)
    {
        var item = new MenuItem { Header = header, Command = command };
        if (gesture != null) item.InputGestureText = gesture;
        return item;
    }

    private void ColumnList_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ListBox list) return;
        if (!_columnLists.Contains(list)) _columnLists.Add(list);
        list.ContextMenu = _modMenu;
    }

    private void ColumnList_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ListBox list) _columnLists.Remove(list);
    }

    private void ColumnList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressBoardSelection) return;
        if (sender is not ListBox list) return;

        if (list.SelectedItems.Count > 0)
        {
            _suppressBoardSelection = true;
            foreach (var other in _columnLists.Where(l => !ReferenceEquals(l, list)))
                other.SelectedItems.Clear();
            _suppressBoardSelection = false;

            _vm.UpdateSelection(list.SelectedItems.Cast<ModItem>());
            return;
        }

        if (!_columnLists.Any(l => l.SelectedItems.Count > 0))
            _vm.UpdateSelection(Array.Empty<ModItem>());
    }

    private void SelectMods(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0) return;
        var wanted = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selected = new List<ModItem>();

        _suppressBoardSelection = true;
        foreach (var list in _columnLists)
        {
            list.SelectedItems.Clear();
            foreach (var mod in list.Items.OfType<ModItem>())
            {
                if (!wanted.Contains(mod.Id)) continue;
                list.SelectedItems.Add(mod);
                selected.Add(mod);
            }
        }
        _suppressBoardSelection = false;

        _vm.UpdateSelection(selected);
    }

    private void ColumnList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox list) return;
        var item = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject);
        if (item == null) return;
        if (_vm.OpenSelectedFolderCommand.CanExecute(null))
            _vm.OpenSelectedFolderCommand.Execute(null);
    }

    private void ColumnList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = false;
        _dragCandidate = null;
        if (sender is not ListBox list) return;

        _dragStart = e.GetPosition(list);

        if (IsWithin<CheckBox>(e.OriginalSource as DependencyObject) ||
            IsWithin<ButtonBase>(e.OriginalSource as DependencyObject))
            return;

        var row = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (row?.DataContext is ModItem mod)
            _dragCandidate = mod;
    }

    private void ColumnList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_isDragging || _dragCandidate == null) return;
        if (sender is not ListBox list) return;

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragCandidate = null;
            return;
        }

        var position = e.GetPosition(list);
        if (Math.Abs(position.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var dragged = _dragCandidate;
        _dragCandidate = null;
        _isDragging = true;
        BeginDragVisuals(dragged.Name);
        try
        {
            DragDrop.DoDragDrop(list, new DataObject(typeof(ModItem), dragged), DragDropEffects.Move);
        }
        finally
        {
            _isDragging = false;
            EndDragVisuals();
        }
    }

    private void BeginDragVisuals(string name)
    {
        var label = new StackPanel { Orientation = Orientation.Horizontal };
        label.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeService.GetBrush("Text"),
            VerticalAlignment = VerticalAlignment.Center
        });
        label.Children.Add(new TextBlock
        {
            Text = "  ·  " + Loc.T("拖动中"),
            FontSize = 10.5,
            Foreground = ThemeService.GetBrush("TextDim"),
            VerticalAlignment = VerticalAlignment.Center
        });

        var ghost = new Border
        {
            Background = ThemeService.GetBrush("Surface3"),
            BorderBrush = ThemeService.GetBrush("Accent"),
            BorderThickness = new Thickness(1.4),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 6, 14, 6),
            Opacity = 0.97,
            Child = label,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 14,
                ShadowDepth = 2,
                Opacity = 0.35
            }
        };

        ghost.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _dragGhostWidth = ghost.DesiredSize.Width;
        _dragGhostHeight = ghost.DesiredSize.Height;

        _dragPopup = new Popup
        {
            Placement = PlacementMode.Absolute,
            AllowsTransparency = true,
            StaysOpen = true,
            IsHitTestVisible = false,
            Child = ghost
        };
        _dragPopup.Opened += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
            new Action(() => MakeClickThrough(ghost)));
        _dragPopup.IsOpen = true;
        UpdateDragPopupPosition();

        _dragFollowTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(15)
        };
        _dragFollowTimer.Tick += (_, _) => UpdateDragPopupPosition();
        _dragFollowTimer.Start();
    }

    // 透明 Popup 仍是顶层 HWND，会挡住 OLE 拖拽的命中测试，必须加 WS_EX_TRANSPARENT 才能穿透
    private static void MakeClickThrough(Visual visual)
    {
        if (PresentationSource.FromVisual(visual) is not HwndSource source) return;
        var style = GetWindowLongPtr(source.Handle, GwlExStyle).ToInt64();
        SetWindowLongPtr(source.Handle, GwlExStyle, new IntPtr(style | WsExTransparent | WsExNoActivate));
    }

    // 拖拽期间 WPF 的 Mouse.GetPosition 会被 OLE 拖拽循环冻结，必须直接读系统光标
    private void UpdateDragPopupPosition()
    {
        if (_dragPopup == null || !GetCursorPos(out var cursor)) return;

        var dpi = VisualTreeHelper.GetDpi(this);
        var work = SystemParameters.WorkArea;
        var cursorX = cursor.X / dpi.DpiScaleX;
        var cursorY = cursor.Y / dpi.DpiScaleY;
        var x = cursorX - _dragGhostWidth / 2;
        var y = cursorY - _dragGhostHeight / 2;

        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - _dragGhostWidth));
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - _dragGhostHeight));

        _dragPopup.HorizontalOffset = x;
        _dragPopup.VerticalOffset = y;
    }

    private void EndDragVisuals()
    {
        if (_dragFollowTimer != null)
        {
            _dragFollowTimer.Stop();
            _dragFollowTimer = null;
        }

        HideDropLine();

        if (_dragPopup != null)
        {
            _dragPopup.IsOpen = false;
            _dragPopup.Child = null;
            _dragPopup = null;
        }
    }

    private void EnsureDropLine(ListBox list)
    {
        if (_dropLine != null && ReferenceEquals(_dropLineList, list)) return;
        HideDropLine();

        if (AdornerLayer.GetAdornerLayer(list) is { } layer)
        {
            _dropLine = new DropInsertionAdorner(list);
            layer.Add(_dropLine);
            _dropLineList = list;
        }
    }

    private void HideDropLine()
    {
        if (_dropLine != null)
        {
            if (VisualTreeHelper.GetParent(_dropLine) is AdornerLayer layer) layer.Remove(_dropLine);
            _dropLine = null;
        }
        _dropLineList = null;
    }

    private void UpdateDropLine(ListBox list, DragEventArgs e)
    {
        if (_dropLine == null) return;

        var row = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (row?.DataContext is ModItem)
        {
            var after = e.GetPosition(row).Y > row.ActualHeight / 2;
            var point = row.TranslatePoint(new Point(0, after ? row.ActualHeight : 0), list);
            var left = row.TranslatePoint(new Point(0, 0), list).X;
            _dropLine.Show(point.Y, left, row.ActualWidth);
        }
        else if (list.Items.Count > 0
                 && list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1) is ListBoxItem last)
        {
            var point = last.TranslatePoint(new Point(0, last.ActualHeight), list);
            _dropLine.Show(point.Y, point.X, last.ActualWidth);
        }
        else
        {
            var y = list.Items.Count > 0 ? Math.Max(0, list.ActualHeight - 8) : 4;
            _dropLine.Show(y, 6, Math.Max(0, list.ActualWidth - 12));
        }
    }

    private void ColumnList_DragOver(object sender, DragEventArgs e)
    {
        if (sender is not ListBox list || !e.Data.GetDataPresent(typeof(ModItem)))
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        e.Effects = DragDropEffects.Move;

        EnsureDropLine(list);
        UpdateDropLine(list, e);
        e.Handled = true;
    }

    private void ColumnList_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is ListBox list && ReferenceEquals(_dropLineList, list))
            HideDropLine();
    }

    private void ColumnList_Drop(object sender, DragEventArgs e)
    {
        if (sender is not ListBox list) return;
        if (e.Data.GetData(typeof(ModItem)) is not ModItem dragged) return;
        if (list.DataContext is not CategoryColumn column) return;

        var row = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
        var target = row?.DataContext as ModItem;
        if (ReferenceEquals(dragged, target)) return;

        var after = row != null && e.GetPosition(row).Y > row.ActualHeight / 2;
        _vm.MoveModTo(dragged, column, target, after);
        e.Handled = true;
    }

    private void ColumnList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox list) return;
        var item = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (item == null) return;
        if (item.IsSelected) return;

        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            list.SelectedItems.Clear();
        item.IsSelected = true;
    }

    private void ColumnHeader_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _columnDragCandidate = null;
        if (sender is not FrameworkElement { DataContext: CategoryColumn { Category: not null } column } element) return;
        if (FindCheckBox(e.OriginalSource as DependencyObject) != null) return;

        _columnDragCandidate = column;
        _columnDragStart = e.GetPosition(element);
    }

    private void ColumnHeader_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_columnDragCandidate == null) return;
        if (sender is not FrameworkElement element) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _columnDragCandidate = null;
            return;
        }

        var position = e.GetPosition(element);
        if (Math.Abs(position.X - _columnDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _columnDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var column = _columnDragCandidate;
        _columnDragCandidate = null;
        BeginDragVisuals(column.Name);
        try
        {
            DragDrop.DoDragDrop(element, new DataObject(typeof(CategoryColumn), column), DragDropEffects.Move);
        }
        finally
        {
            HideColumnDropLine();
            EndDragVisuals();
        }
    }

    private void ColumnHeader_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        => _columnDragCandidate = null;

    private void CategoryColumn_DragOver(object sender, DragEventArgs e)
    {
        if (sender is not Border border || border.DataContext is not CategoryColumn) return;
        if (!e.Data.GetDataPresent(typeof(CategoryColumn))) return;

        e.Effects = DragDropEffects.Move;
        EnsureColumnDropLine(border);
        var after = e.GetPosition(border).X > border.ActualWidth / 2;
        _columnDropLine?.Show(after ? Math.Max(1, border.ActualWidth - 2) : 1);
        e.Handled = true;
    }

    private void CategoryColumn_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is Border border && ReferenceEquals(_columnDropOwner, border))
            HideColumnDropLine();
    }

    private void CategoryColumn_Drop(object sender, DragEventArgs e)
    {
        if (sender is not Border border || border.DataContext is not CategoryColumn target) return;
        if (e.Data.GetData(typeof(CategoryColumn)) is not CategoryColumn moving) return;
        if (moving.Category == null) return;

        var after = e.GetPosition(border).X > border.ActualWidth / 2;
        HideColumnDropLine();
        _vm.MoveCategoryTo(moving.Category, target.Category, after);
        e.Handled = true;
    }

    private void EnsureColumnDropLine(Border border)
    {
        if (_columnDropLine != null && ReferenceEquals(_columnDropOwner, border)) return;
        HideColumnDropLine();

        if (AdornerLayer.GetAdornerLayer(border) is { } layer)
        {
            _columnDropLine = new ColumnDropAdorner(border);
            layer.Add(_columnDropLine);
            _columnDropOwner = border;
        }
    }

    private void HideColumnDropLine()
    {
        if (_columnDropLine != null)
        {
            if (VisualTreeHelper.GetParent(_columnDropLine) is AdornerLayer layer) layer.Remove(_columnDropLine);
            _columnDropLine = null;
        }
        _columnDropOwner = null;
    }

    private static CheckBox? FindCheckBox(DependencyObject? source)
    {
        var current = source;
        while (current != null)
        {
            if (current is CheckBox box) return box;
            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }

    private void ColumnHeaderCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: CategoryColumn column }) return;
        var enable = !column.Mods.All(m => m.IsEnabled);
        foreach (var mod in column.Mods) mod.IsEnabled = enable;
    }

    private void ProfilesButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.ShowProfilesMenu(ProfilesButton);
    }

    private void CategoryRename_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is CategoryColumn { Category: not null } column)
            _vm.RenameCategory(column.Category);
        e.Handled = true;
    }

    private void CategoryColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is UIElement element &&
            (sender as FrameworkElement)?.DataContext is CategoryColumn { Category: not null } column)
            _vm.ShowColorMenu(column.Category, element);
        e.Handled = true;
    }

    private void CategoryMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is UIElement element &&
            (sender as FrameworkElement)?.DataContext is CategoryColumn { Category: not null } column)
            _vm.ShowCategoryAdminMenu(column.Category, element);
        e.Handled = true;
    }

    private void ColumnHeader_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element) return;
        if (element.DataContext is not CategoryColumn { Category: not null } column) return;

        _vm.ShowCategoryAdminMenu(column.Category, element);
        e.Handled = true;
    }

    private static ListBox? FindContainingList(DependencyObject? source)
    {
        var current = source;
        while (current != null)
        {
            if (current is ListBox list) return list;
            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }

    private static T? FindDescendant<T>(DependencyObject? root) where T : DependencyObject
    {
        if (root == null) return null;
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            if (FindDescendant<T>(child) is { } nested) return nested;
        }
        return null;
    }

    private void Board_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0) return;

        var list = FindContainingList(e.OriginalSource as DependencyObject);
        if (list != null && FindDescendant<ScrollViewer>(list) is { } listScroll &&
            listScroll.ScrollableHeight > 0.5)
        {
            listScroll.ScrollToVerticalOffset(
                Math.Clamp(listScroll.VerticalOffset - e.Delta * 0.5, 0, listScroll.ScrollableHeight));
            e.Handled = true;
            return;
        }

        if (BoardScroll.ScrollableWidth > 0.5)
        {
            BoardScroll.ScrollToHorizontalOffset(
                Math.Clamp(BoardScroll.HorizontalOffset - e.Delta * 0.6, 0, BoardScroll.ScrollableWidth));
            e.Handled = true;
        }
    }

    private static bool IsWithin<T>(DependencyObject? source) where T : DependencyObject
    {
        var current = source;
        while (current != null)
        {
            if (current is T) return true;
            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;

        if (e.Key == Key.F5)
        {
            if (_vm.RefreshCommand.CanExecute(null)) _vm.RefreshCommand.Execute(null);
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.S)
        {
            if (_vm.SaveCommand.CanExecute(null)) _vm.SaveCommand.Execute(null);
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.F)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (!ctrl && e.Key == Key.Space &&
                 FindContainingList(Keyboard.FocusedElement as DependencyObject) is { } list)
        {
            _vm.ToggleSelection();
            e.Handled = true;
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _vm.PersistWindowSize(Width, Height);
        if (!_vm.ConfirmClose()) e.Cancel = true;
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        ApplyTitleBarTheme();
    }

    private void ApplyTitleBarTheme()
    {
        if (_hwnd == IntPtr.Zero) return;
        try
        {
            var dark = ThemeService.Current == AppTheme.Dark ? 1 : 0;
            if (DwmSetWindowAttribute(_hwnd, 20, ref dark, sizeof(int)) != 0)
                DwmSetWindowAttribute(_hwnd, 19, ref dark, sizeof(int));
            SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0,
                SwpNoMove | SwpNoSize | SwpNoZOrder | SwpFrameChanged);
        }
        catch
        {
            // Title bar color is cosmetic; ignore failures on older Windows builds.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpFrameChanged = 0x0020;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
