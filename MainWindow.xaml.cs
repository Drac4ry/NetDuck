using System.Drawing;
using System.Windows;
using Point = System.Windows.Point;
using Icon = System.Drawing.Icon;
using Bitmap = System.Drawing.Bitmap;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NetDuck.Models;
using NetDuck.Native;
using NetDuck.Services;
using NetDuck.ViewModels;

namespace NetDuck;

public partial class MainWindow : Window
{
    private enum DockEdge
    {
        Left,
        Right,
        Top,
        Bottom
    }

    private const double EdgeMargin = 8;
    private const double BarThickness = 5;
    private const double CompactHeight = 220;
    private const double MinimumWidth = 120;
    private const double MinimumExpandedHeight = 420;
    private const double EdgeTolerance = 18;
    private const double DockSnapDistance = 32;

    private readonly AppSettings _settings = AppSettings.Load();
    private readonly TrafficStore _trafficStore;
    private readonly NetworkMonitorService _monitor;
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _cursorTimer;
    private readonly DispatcherTimer _hideTimer;
    private readonly bool _startHidden;
    private IntPtr _windowHandle;
    private TrayIcon? _trayIcon;
    private ResourceDictionary? _themeDictionary;

    private DockEdge _edge;
    private Rect _expandedBounds;
    private bool _isDocked;
    private bool _expanded = true;
    private bool _autoHide = true;
    private bool _detailsPinned;
    private bool _resumeDetails;
    private bool _suppressHoverDetailsUntilLeave;
    private bool _dragging;
    private bool _resizing;
    private bool _hiddenToTray;
    private long _lastActivity = Environment.TickCount64;
    private long _transitionUntil;
    private string _trayToolTip = "NetDuck 网络流量监控";

    public MainWindow()
    {
        _startHidden = Environment.GetCommandLineArgs().Contains("--hidden", StringComparer.OrdinalIgnoreCase);
        _trafficStore = new TrafficStore(_settings.ResetTotalsOnRestart);
        _monitor = new NetworkMonitorService(_trafficStore);
        _viewModel = new MainViewModel(_settings, _monitor.ResetApplication, _monitor.ResetAllTotals);

        InitializeComponent();
        DataContext = _viewModel;
        _edge = ParseDockEdge(_settings.DockEdge);
        _isDocked = _settings.IsDocked;
        if (_isDocked && !_viewModel.EnableBottomDock && _edge == DockEdge.Bottom)
        {
            _edge = DockEdge.Right;
        }

        _autoHide = _viewModel.AutoHide;
        ResizeLayer.Visibility = Visibility.Visible;
        Width = Math.Max(MinimumWidth, _settings.WindowWidth);
        Topmost = _viewModel.AlwaysOnTop;
        ApplyTheme(_viewModel.SelectedTheme.Key);
        UpdateAutoHideButton();

        _cursorTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _cursorTimer.Tick += CursorTimer_Tick;

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (_expanded && _autoHide && !_hiddenToTray && !IsCursorInsideWindow())
            {
                Collapse();
            }
        };

        _viewModel.AutoStartChanged += (_, _) => StartupService.SetEnabled(_viewModel.AutoStart);
        _viewModel.AlwaysOnTopChanged += (_, _) => Topmost = _viewModel.AlwaysOnTop;
        _viewModel.AutoHideChanged += ViewModel_AutoHideChanged;
        _viewModel.BottomDockChanged += ViewModel_BottomDockChanged;
        _viewModel.TrayOnlyChanged += ViewModel_TrayOnlyChanged;
        _viewModel.BarLengthChanged += ViewModel_BarLengthChanged;
        _viewModel.ThemeChanged += (_, key) => ApplyTheme(key);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _windowHandle = new WindowInteropHelper(this).Handle;
        Win32.RegisterHotKey(_windowHandle, Win32.HotkeyId, Win32.ModControl | Win32.ModAlt | Win32.ModNoRepeat, Win32.KeyM);
        HwndSource.FromHwnd(_windowHandle)?.AddHook(HwndHook);
        InitializeTrayIcon();
    }

    private void InitializeTrayIcon()
    {
        _trayIcon?.Dispose();
        _trayIcon = new TrayIcon(_windowHandle, CreateTrayIcon());
        _trayIcon.Activated += (_, _) => ShowFromTray();
        _trayIcon.MenuRequested += (_, _) => Dispatcher.BeginInvoke(OpenTrayMenu);
        _trayIcon.UpdateToolTip(_trayToolTip);
    }

    private IntPtr HwndHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == Win32.WmHotkey && wParam.ToInt32() == Win32.HotkeyId)
        {
            ToggleExpanded();
            handled = true;
        }
        else if (message == App.ActivateExistingMessage)
        {
            ShowFromTray();
            handled = true;
        }
        else if (message == Win32.TaskbarCreatedMessage)
        {
            InitializeTrayIcon();
            handled = true;
        }

        if (_trayIcon?.HandleMessage(message, wParam, lParam) == true)
        {
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var workArea = SystemParameters.WorkArea;
        var width = Clamp(Math.Max(MinimumWidth, _settings.WindowWidth), MinimumWidth, workArea.Width - EdgeMargin * 2);
        var expandedHeight = Clamp(_settings.ExpandedHeight, Math.Min(MinimumExpandedHeight, workArea.Height - EdgeMargin * 2), workArea.Height - EdgeMargin * 2);
        double left;
        double top;
        if (_isDocked)
        {
            left = _edge switch
            {
                DockEdge.Left => workArea.Left + EdgeMargin,
                DockEdge.Right => workArea.Right - width - EdgeMargin,
                _ => Clamp((workArea.Width - width) / 2, workArea.Left + EdgeMargin, workArea.Right - width - EdgeMargin)
            };
            top = _edge switch
            {
                DockEdge.Top => workArea.Top + EdgeMargin,
                DockEdge.Bottom => workArea.Bottom - expandedHeight - EdgeMargin,
                _ => Clamp((workArea.Height - expandedHeight) / 2, workArea.Top + EdgeMargin, workArea.Bottom - expandedHeight - EdgeMargin)
            };
        }
        else
        {
            left = Clamp(_settings.WindowLeft ?? (workArea.Width - width) / 2, workArea.Left + EdgeMargin, workArea.Right - width - EdgeMargin);
            top = Clamp(_settings.WindowTop ?? (workArea.Height - expandedHeight) / 2, workArea.Top + EdgeMargin, workArea.Bottom - expandedHeight - EdgeMargin);
        }

        Width = width;
        _expandedBounds = new Rect(left, top, width, expandedHeight);
        Left = left;
        Top = top;
        Height = CompactHeight;
        _viewModel.IsDetailsVisible = false;

        _monitor.SnapshotUpdated += Monitor_SnapshotUpdated;
        _monitor.Start();
        _cursorTimer.Start();

        if (_viewModel.TrayOnly)
        {
            HideToTray();
        }
        else if (_startHidden)
        {
            Collapse(true);
        }
        else
        {
            ScheduleCollapse();
        }
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        _cursorTimer.Stop();
        _hideTimer.Stop();
        _monitor.SnapshotUpdated -= Monitor_SnapshotUpdated;
        _monitor.Dispose();
        _trafficStore.Dispose();
        _trayIcon?.Dispose();
        SaveWindowSettings();

        if (_windowHandle != IntPtr.Zero)
        {
            Win32.UnregisterHotKey(_windowHandle, Win32.HotkeyId);
        }
    }

    private void Monitor_SnapshotUpdated(object? sender, MonitorSnapshot snapshot)
    {
        if (Dispatcher.CheckAccess())
        {
            _viewModel.ApplySnapshot(snapshot);
            UpdateTrayToolTip();
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            _viewModel.ApplySnapshot(snapshot);
            UpdateTrayToolTip();
        }));
    }

    private void DragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _hiddenToTray)
        {
            return;
        }

        _lastActivity = Environment.TickCount64;
        _dragging = true;
        FreezeWindowBounds();
        try
        {
            DragMove();
        }
        finally
        {
            _dragging = false;
            SnapToNearestEdge();
        }
    }

    private void Window_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragging || _resizing || _hiddenToTray || IsTransitioning())
        {
            return;
        }

        _lastActivity = Environment.TickCount64;
        if (!_expanded)
        {
            Expand();
            return;
        }

        if (!_detailsPinned && !_suppressHoverDetailsUntilLeave && !_viewModel.IsDetailsVisible)
        {
            SetDetailsVisible(true);
        }
    }

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        _lastActivity = Environment.TickCount64;
        _suppressHoverDetailsUntilLeave = false;
        if (_expanded && !_detailsPinned && _viewModel.IsDetailsVisible)
        {
            SetDetailsVisible(false);
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_hiddenToTray)
            {
                ShowFromTray();
            }
            else
            {
                Collapse(true);
            }

            e.Handled = true;
        }
    }

    private void AutoHideButton_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.AutoHide = !_viewModel.AutoHide;
    }

    private void DetailsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.IsDetailsVisible)
        {
            _detailsPinned = false;
            _suppressHoverDetailsUntilLeave = true;
            SetDetailsVisible(false);
        }
        else
        {
            _detailsPinned = true;
            _suppressHoverDetailsUntilLeave = false;
            SetDetailsVisible(true);
        }

        _lastActivity = Environment.TickCount64;
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        OpenSettings();
    }

    private void HideToTrayButton_Click(object sender, RoutedEventArgs e)
    {
        HideToTray();
    }

    private void ExitButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void CursorTimer_Tick(object? sender, EventArgs e)
    {
        if (_hiddenToTray || _dragging || _resizing || IsTransitioning() || !Win32.GetCursorPos(out var cursor))
        {
            return;
        }

        var position = GetCursorInDip(cursor);
        if (!_expanded)
        {
            if (IsNearCollapsedBar(position))
            {
                Expand();
            }

            return;
        }

        if (!_isDocked || !_autoHide)
        {
            return;
        }

        var insideWindow = new Rect(Left, Top, Width, Height).Contains(position);
        if (insideWindow)
        {
            if (!_detailsPinned && !_suppressHoverDetailsUntilLeave && !_viewModel.IsDetailsVisible)
            {
                SetDetailsVisible(true);
            }

            _lastActivity = Environment.TickCount64;
            return;
        }

        if (IsNearDockEdge(position))
        {
            _lastActivity = Environment.TickCount64;
            return;
        }

        if (Environment.TickCount64 - _lastActivity > 1400)
        {
            Collapse();
        }
    }

    private void ToggleExpanded()
    {
        if (IsTransitioning())
        {
            return;
        }

        if (_hiddenToTray)
        {
            ShowFromTray();
            return;
        }

        if (_expanded)
        {
            Collapse(true);
        }
        else
        {
            Expand();
        }
    }

    private void Expand()
    {
        if (_expanded || _hiddenToTray)
        {
            return;
        }

        _hideTimer.Stop();
        MainPanel.Visibility = Visibility.Visible;
        CollapsedBar.Visibility = Visibility.Collapsed;
        ResizeLayer.Visibility = Visibility.Visible;
        _expandedBounds = ClampBounds(_expandedBounds);
        var showDetails = _detailsPinned || _resumeDetails;
        _viewModel.IsDetailsVisible = showDetails;
        AnimateTo(GetExpandedTarget(showDetails));
        _resumeDetails = false;
        _suppressHoverDetailsUntilLeave = false;
        _expanded = true;
        _lastActivity = Environment.TickCount64;
        ScheduleCollapse();
    }

    private void Collapse(bool force = false)
    {
        if (!_isDocked || !_expanded || (!_autoHide && !force) || _hiddenToTray || (_edge == DockEdge.Bottom && !_viewModel.EnableBottomDock))
        {
            return;
        }

        _hideTimer.Stop();
        _resumeDetails = _viewModel.IsDetailsVisible;
        FreezeWindowBounds();
        _expandedBounds = ClampBounds(new Rect(Left, Top, _expandedBounds.Width, _expandedBounds.Height));
        MainPanel.Visibility = Visibility.Collapsed;
        CollapsedBar.Visibility = Visibility.Visible;
        ResizeLayer.Visibility = Visibility.Collapsed;
        var horizontal = _edge is DockEdge.Top or DockEdge.Bottom;
        VerticalBarLayout.Visibility = horizontal ? Visibility.Collapsed : Visibility.Visible;
        HorizontalBarLayout.Visibility = horizontal ? Visibility.Visible : Visibility.Collapsed;
        AnimateTo(GetCollapsedTarget());
        _expanded = false;
        SaveWindowSettings();
    }

    private void SetDetailsVisible(bool visible)
    {
        if (!_expanded)
        {
            _viewModel.IsDetailsVisible = visible;
            return;
        }

        _viewModel.IsDetailsVisible = visible;
        _hideTimer.Stop();
        AnimateTo(GetExpandedTarget(visible));
        _lastActivity = Environment.TickCount64;
    }

    private void SnapToNearestEdge()
    {
        var current = ClampBounds(new Rect(Left, Top, _expandedBounds.Width, _expandedBounds.Height));
        var nearest = FindNearestEdge(current, _viewModel.EnableBottomDock);
        FreezeWindowBounds();
        _expanded = true;
        MainPanel.Visibility = Visibility.Visible;
        CollapsedBar.Visibility = Visibility.Collapsed;
        ResizeLayer.Visibility = Visibility.Visible;

        if (nearest.Distance > DockSnapDistance)
        {
            _isDocked = false;
            _expandedBounds = current;
            AnimateTo(GetExpandedTarget(_viewModel.IsDetailsVisible));
            _lastActivity = Environment.TickCount64;
            SaveWindowSettings();
            return;
        }

        _isDocked = true;
        _edge = nearest.Edge;
        _expandedBounds = ClampBounds(GetDockedExpandedBounds(current));
        AnimateTo(GetExpandedTarget(_viewModel.IsDetailsVisible));
        _lastActivity = Environment.TickCount64;
        SaveWindowSettings();
        ScheduleCollapse();
    }

    private (DockEdge Edge, double Distance) FindNearestEdge(Rect current, bool includeBottom)
    {
        var workArea = SystemParameters.WorkArea;
        var candidates = new List<(DockEdge Edge, double Distance)>
        {
            (DockEdge.Right, Math.Abs(workArea.Right - current.Right)),
            (DockEdge.Left, Math.Abs(current.Left - workArea.Left)),
            (DockEdge.Top, Math.Abs(current.Top - workArea.Top))
        };
        if (includeBottom)
        {
            candidates.Add((DockEdge.Bottom, Math.Abs(workArea.Bottom - current.Bottom)));
        }

        return candidates.OrderBy(static item => item.Distance).First();
    }

    private Rect GetDockedExpandedBounds(Rect current)
    {
        var workArea = SystemParameters.WorkArea;
        return _edge switch
        {
            DockEdge.Right => new Rect(workArea.Right - current.Width - EdgeMargin, current.Top, current.Width, current.Height),
            DockEdge.Left => new Rect(workArea.Left + EdgeMargin, current.Top, current.Width, current.Height),
            DockEdge.Top => new Rect(current.Left, workArea.Top + EdgeMargin, current.Width, current.Height),
            DockEdge.Bottom => new Rect(current.Left, workArea.Bottom - current.Height - EdgeMargin, current.Width, current.Height),
            _ => current
        };
    }

    private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!_expanded || sender is not Thumb thumb)
        {
            return;
        }

        var resizeLeft = thumb.Name.Contains("Left", StringComparison.Ordinal);
        var resizeRight = thumb.Name.Contains("Right", StringComparison.Ordinal);
        var resizeTop = thumb.Name.Contains("Top", StringComparison.Ordinal);
        var resizeBottom = thumb.Name.Contains("Bottom", StringComparison.Ordinal);
        if (!resizeLeft && !resizeRight && !resizeTop && !resizeBottom)
        {
            return;
        }

        _resizing = true;
        _hideTimer.Stop();
        FreezeWindowBounds();
        if ((resizeTop || resizeBottom) && !_viewModel.IsDetailsVisible)
        {
            _viewModel.IsDetailsVisible = true;
            Height = Clamp(_expandedBounds.Height, Math.Min(MinimumExpandedHeight, SystemParameters.WorkArea.Height - EdgeMargin * 2), SystemParameters.WorkArea.Height - EdgeMargin * 2);
        }

        var workArea = SystemParameters.WorkArea;
        var oldLeft = Left;
        var oldTop = Top;
        var oldRight = Left + Width;
        var oldBottom = Top + Height;
        var maximumWidth = workArea.Width - EdgeMargin * 2;
        if (resizeLeft)
        {
            maximumWidth = Math.Min(maximumWidth, oldRight - workArea.Left - EdgeMargin);
        }

        if (resizeRight)
        {
            maximumWidth = Math.Min(maximumWidth, workArea.Right - EdgeMargin - oldLeft);
        }

        var width = Clamp(Width + (resizeLeft ? -e.HorizontalChange : 0) + (resizeRight ? e.HorizontalChange : 0), MinimumWidth, Math.Max(MinimumWidth, maximumWidth));
        var height = Height;
        if (resizeTop || resizeBottom)
        {
            var maximumHeight = workArea.Height - EdgeMargin * 2;
            if (resizeTop)
            {
                maximumHeight = Math.Min(maximumHeight, oldBottom - workArea.Top - EdgeMargin);
            }

            if (resizeBottom)
            {
                maximumHeight = Math.Min(maximumHeight, workArea.Bottom - EdgeMargin - oldTop);
            }

            var minimumHeight = Math.Min(MinimumExpandedHeight, workArea.Height - EdgeMargin * 2);
            height = Clamp(Height + (resizeTop ? -e.VerticalChange : 0) + (resizeBottom ? e.VerticalChange : 0), minimumHeight, Math.Max(minimumHeight, maximumHeight));
        }

        var left = resizeLeft ? oldRight - width : oldLeft;
        var top = resizeTop ? oldBottom - height : oldTop;
        Width = width;
        Height = height;
        Left = Clamp(left, workArea.Left + EdgeMargin, workArea.Right - width - EdgeMargin);
        Top = Clamp(top, workArea.Top + EdgeMargin, workArea.Bottom - height - EdgeMargin);
        _expandedBounds = new Rect(Left, Top, width, _viewModel.IsDetailsVisible ? height : _expandedBounds.Height);
        _lastActivity = Environment.TickCount64;
    }

    private void ResizeThumb_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        _resizing = false;
        _expandedBounds = ClampBounds(_expandedBounds);
        SaveWindowSettings();
        ScheduleCollapse();
    }

    private void ScheduleCollapse()
    {
        if (!_isDocked || !_autoHide || _hiddenToTray)
        {
            return;
        }

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private Rect GetExpandedTarget(bool showDetails)
    {
        var bounds = ClampBounds(_expandedBounds);
        var height = showDetails ? bounds.Height : CompactHeight;
        var top = _isDocked && _edge == DockEdge.Bottom ? bounds.Bottom - height : bounds.Top;
        return new Rect(bounds.Left, top, bounds.Width, height);
    }

    private Rect GetCollapsedTarget()
    {
        var workArea = SystemParameters.WorkArea;
        var bounds = ClampBounds(_expandedBounds);
        var configuredLength = Math.Clamp(_settings.BarLength, 80, 600);
        if (_edge is DockEdge.Top or DockEdge.Bottom)
        {
            var horizontalLength = Math.Min(configuredLength, workArea.Width - EdgeMargin * 2);
            var left = Clamp(bounds.Left + (bounds.Width - horizontalLength) / 2, workArea.Left, workArea.Right - horizontalLength);
            var top = _edge == DockEdge.Top ? workArea.Top : workArea.Bottom - BarThickness;
            return new Rect(left, top, horizontalLength, BarThickness);
        }

        var verticalLength = Math.Min(configuredLength, workArea.Height - EdgeMargin * 2);
        var sideLeft = _edge == DockEdge.Right ? workArea.Right - BarThickness : workArea.Left;
        var sideTop = Clamp(bounds.Top + (bounds.Height - verticalLength) / 2, workArea.Top, workArea.Bottom - verticalLength);
        return new Rect(sideLeft, sideTop, BarThickness, verticalLength);
    }

    private void AnimateTo(Rect target)
    {
        _transitionUntil = Environment.TickCount64 + 220;
        var duration = TimeSpan.FromMilliseconds(180);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var leftAnimation = new DoubleAnimation(Left, target.Left, duration) { EasingFunction = easing };
        var topAnimation = new DoubleAnimation(Top, target.Top, duration) { EasingFunction = easing };
        var widthAnimation = new DoubleAnimation(Width, target.Width, duration) { EasingFunction = easing };
        var heightAnimation = new DoubleAnimation(Height, target.Height, duration) { EasingFunction = easing };
        BeginAnimation(LeftProperty, leftAnimation);
        BeginAnimation(TopProperty, topAnimation);
        BeginAnimation(WidthProperty, widthAnimation);
        BeginAnimation(HeightProperty, heightAnimation);
    }

    private void FreezeWindowBounds()
    {
        _transitionUntil = 0;
        var left = Left;
        var top = Top;
        var width = Width;
        var height = Height;
        BeginAnimation(LeftProperty, null);
        BeginAnimation(TopProperty, null);
        BeginAnimation(WidthProperty, null);
        BeginAnimation(HeightProperty, null);
        Left = left;
        Top = top;
        Width = width;
        Height = height;
    }

    private bool IsTransitioning()
    {
        return Environment.TickCount64 < _transitionUntil;
    }

    private bool IsCursorInsideWindow()
    {
        return Win32.GetCursorPos(out var cursor) && new Rect(Left, Top, Width, Height).Contains(GetCursorInDip(cursor));
    }

    private Point GetCursorInDip(Win32.Point cursor)
    {
        var point = new Point(cursor.X, cursor.Y);
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget is null
            ? point
            : source.CompositionTarget.TransformFromDevice.Transform(point);
    }

    private bool IsNearCollapsedBar(Point cursor)
    {
        var bounds = new Rect(Left - EdgeTolerance, Top - EdgeTolerance, Width + EdgeTolerance * 2, Height + EdgeTolerance * 2);
        return bounds.Contains(cursor);
    }

    private bool IsNearDockEdge(Point cursor)
    {
        if (!_isDocked)
        {
            return false;
        }

        var workArea = SystemParameters.WorkArea;
        var bounds = ClampBounds(_expandedBounds);
        return _edge switch
        {
            DockEdge.Right => cursor.X >= workArea.Right - EdgeTolerance && cursor.Y >= bounds.Top - EdgeTolerance && cursor.Y <= bounds.Bottom + EdgeTolerance,
            DockEdge.Left => cursor.X <= workArea.Left + EdgeTolerance && cursor.Y >= bounds.Top - EdgeTolerance && cursor.Y <= bounds.Bottom + EdgeTolerance,
            DockEdge.Top => cursor.Y <= workArea.Top + EdgeTolerance && cursor.X >= bounds.Left - EdgeTolerance && cursor.X <= bounds.Right + EdgeTolerance,
            DockEdge.Bottom => _viewModel.EnableBottomDock && cursor.Y >= workArea.Bottom - EdgeTolerance && cursor.X >= bounds.Left - EdgeTolerance && cursor.X <= bounds.Right + EdgeTolerance,
            _ => false
        };
    }

    private Rect ClampBounds(Rect bounds)
    {
        var workArea = SystemParameters.WorkArea;
        var width = Math.Min(bounds.Width, workArea.Width - EdgeMargin * 2);
        var height = Math.Min(bounds.Height, workArea.Height - EdgeMargin * 2);
        var left = Clamp(bounds.Left, workArea.Left + EdgeMargin, workArea.Right - width - EdgeMargin);
        var top = Clamp(bounds.Top, workArea.Top + EdgeMargin, workArea.Bottom - height - EdgeMargin);
        return new Rect(left, top, width, height);
    }

    private void ViewModel_AutoHideChanged(object? sender, EventArgs e)
    {
        _autoHide = _viewModel.AutoHide;
        UpdateAutoHideButton();
        if (_autoHide)
        {
            ScheduleCollapse();
        }
        else
        {
            _hideTimer.Stop();
            Expand();
        }
    }

    private void ViewModel_BottomDockChanged(object? sender, EventArgs e)
    {
        if (_viewModel.EnableBottomDock || !_isDocked || _edge != DockEdge.Bottom)
        {
            return;
        }

        var current = ClampBounds(_expandedBounds);
        var nearest = FindNearestEdge(current, false);
        FreezeWindowBounds();
        if (nearest.Distance <= DockSnapDistance)
        {
            _edge = nearest.Edge;
            _expandedBounds = ClampBounds(GetDockedExpandedBounds(current));
            if (!_hiddenToTray)
            {
                if (_expanded)
                {
                    AnimateTo(GetExpandedTarget(_viewModel.IsDetailsVisible));
                }
                else
                {
                    AnimateTo(GetCollapsedTarget());
                }
            }
        }
        else
        {
            _isDocked = false;
            _expandedBounds = current;
            if (!_hiddenToTray)
            {
                _expanded = true;
                MainPanel.Visibility = Visibility.Visible;
                CollapsedBar.Visibility = Visibility.Collapsed;
                ResizeLayer.Visibility = Visibility.Visible;
                AnimateTo(GetExpandedTarget(_viewModel.IsDetailsVisible));
            }
        }

        SaveWindowSettings();
    }

    private void ViewModel_TrayOnlyChanged(object? sender, EventArgs e)
    {
        if (_viewModel.TrayOnly)
        {
            HideToTray();
        }
        else
        {
            ShowFromTray();
        }
    }

    private void ViewModel_BarLengthChanged(object? sender, EventArgs e)
    {
        if (_isDocked && !_expanded && !_hiddenToTray)
        {
            FreezeWindowBounds();
            AnimateTo(GetCollapsedTarget());
        }
    }

    private void UpdateAutoHideButton()
    {
        AutoHideButton.Content = _autoHide ? "固定" : "自动隐藏";
        AutoHideButton.ToolTip = _autoHide ? "关闭自动贴边隐藏" : "开启自动贴边隐藏";
    }

    private void OpenSettings()
    {
        ShowFromTray();
        _detailsPinned = true;
        _suppressHoverDetailsUntilLeave = false;
        _viewModel.IsSettingsTabSelected = true;
        SetDetailsVisible(true);
        Activate();
    }

    private void HideToTray()
    {
        if (_hiddenToTray)
        {
            return;
        }

        _resumeDetails = _viewModel.IsDetailsVisible;
        FreezeWindowBounds();
        _expandedBounds = ClampBounds(new Rect(Left, Top, _expandedBounds.Width, _expandedBounds.Height));
        _expanded = false;
        _hiddenToTray = true;
        ResizeLayer.Visibility = Visibility.Collapsed;
        _hideTimer.Stop();
        _cursorTimer.Stop();
        Visibility = Visibility.Collapsed;
        SaveWindowSettings();
    }

    private void ShowFromTray()
    {
        if (_hiddenToTray)
        {
            _hiddenToTray = false;
            Visibility = Visibility.Visible;
            _cursorTimer.Start();
        }

        if (!_expanded)
        {
            Expand();
        }

        Activate();
    }

    private void OpenTrayMenu()
    {
        const uint mfString = 0x00000000;
        const uint mfChecked = 0x00000008;
        const uint mfSeparator = 0x00000800;
        const uint tpmLeftAlign = 0x00000008;
        const uint tpmRightButton = 0x00000002;
        const uint tpmNonNotify = 0x00000080;
        const uint tpmReturnCommand = 0x00000100;

        var menu = Win32.CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        void AppendItem(int id, string text, bool isChecked = false)
        {
            Win32.AppendMenu(menu, mfString | (isChecked ? mfChecked : 0), new IntPtr(id), text);
        }

        try
        {
            AppendItem(1, "显示 NetDuck");
            AppendItem(2, "设置");
            Win32.AppendMenu(menu, mfSeparator, IntPtr.Zero, string.Empty);
            AppendItem(3, "自动贴边隐藏", _viewModel.AutoHide);
            AppendItem(4, "启用底部贴边", _viewModel.EnableBottomDock);
            AppendItem(5, "仅托盘模式", _viewModel.TrayOnly);
            AppendItem(6, "开机启动", _viewModel.AutoStart);
            AppendItem(7, "总是置顶", _viewModel.AlwaysOnTop);
            Win32.AppendMenu(menu, mfSeparator, IntPtr.Zero, string.Empty);
            AppendItem(8, "退出");

            if (!Win32.GetCursorPos(out var cursor))
            {
                return;
            }

            Win32.SetForegroundWindow(_windowHandle);
            var command = Win32.TrackPopupMenuEx(
                menu,
                tpmLeftAlign | tpmRightButton | tpmNonNotify | tpmReturnCommand,
                cursor.X,
                cursor.Y,
                _windowHandle,
                IntPtr.Zero);

            switch (command)
            {
                case 1:
                    ShowFromTray();
                    break;
                case 2:
                    ShowFromTray();
                    OpenSettings();
                    break;
                case 3:
                    _viewModel.AutoHide = !_viewModel.AutoHide;
                    break;
                case 4:
                    _viewModel.EnableBottomDock = !_viewModel.EnableBottomDock;
                    break;
                case 5:
                    _viewModel.TrayOnly = !_viewModel.TrayOnly;
                    break;
                case 6:
                    _viewModel.AutoStart = !_viewModel.AutoStart;
                    break;
                case 7:
                    _viewModel.AlwaysOnTop = !_viewModel.AlwaysOnTop;
                    break;
                case 8:
                    Close();
                    break;
            }
        }
        finally
        {
            Win32.DestroyMenu(menu);
        }
    }

    private void UpdateTrayToolTip()
    {
        _trayToolTip = $"NetDuck\n上传 {_viewModel.UploadSpeed}\n下载 {_viewModel.DownloadSpeed}";
        _trayIcon?.UpdateToolTip(_trayToolTip);
    }

    private void ApplyTheme(string key)
    {
        var fileName = key switch
        {
            "fresh" => "Fresh.xaml",
            "eyecare" => "EyeCare.xaml",
            "pink" => "Pink.xaml",
            _ => "Midnight.xaml"
        };
        var dictionary = new ResourceDictionary
        {
            Source = new Uri($"/Themes/{fileName}", UriKind.Relative)
        };

        if (_themeDictionary is not null)
        {
            Application.Current.Resources.MergedDictionaries.Remove(_themeDictionary);
        }

        _themeDictionary = dictionary;
        Application.Current.Resources.MergedDictionaries.Add(dictionary);
    }

    private static Icon CreateTrayIcon()
    {
        try
        {
            var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/NetDuck.png"))?.Stream;
            if (stream is not null)
            {
                using (stream)
                using (var bitmap = new Bitmap(stream))
                {
                    var handle = bitmap.GetHicon();
                    var icon = System.Drawing.Icon.FromHandle(handle);
                    var clone = (Icon)icon.Clone();
                    icon.Dispose();
                    Win32.DestroyIcon(handle);
                    return clone;
                }
            }
        }
        catch
        {
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    private void SaveWindowSettings()
    {
        _settings.IsDocked = _isDocked;
        _settings.DockEdge = _edge.ToString().ToLowerInvariant();
        _settings.WindowWidth = _expandedBounds.Width;
        _settings.ExpandedHeight = _expandedBounds.Height;
        if (!_isDocked)
        {
            _settings.WindowLeft = _expandedBounds.Left;
            _settings.WindowTop = _expandedBounds.Top;
        }

        _settings.Save();
    }

    private static DockEdge ParseDockEdge(string value)
    {
        return value?.ToLowerInvariant() switch
        {
            "left" => DockEdge.Left,
            "top" => DockEdge.Top,
            "bottom" => DockEdge.Bottom,
            _ => DockEdge.Right
        };
    }

    private static double Clamp(double value, double minimum, double maximum)
    {
        return Math.Max(minimum, Math.Min(maximum, value));
    }
}
