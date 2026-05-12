using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using System.Windows.Input;
using WinForms = System.Windows.Forms;

namespace FakeScreen;

public partial class OverlayWindow : Window
{
    private IntPtr _windowHandle;
    private bool _isInteractionLocked;
    private readonly DispatcherTimer _hoverTimer;
    private DateTime _nextTopmostRefreshAtUtc = DateTime.MinValue;
    private double _baseOpacity = 0.8;
    private double _hoverOpacity = 0.06;
    private bool _isHoverFaded;
    private OverlayAnchor? _anchor;

    public event EventHandler<OverlayAnchor>? AnchorChanged;

    private void MoveHandle_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Activate();
        Focus();
        e.Handled = true;
    }

    public OverlayWindow()
    {
        InitializeComponent();
        _hoverTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(90)
        };
        _hoverTimer.Tick += HoverTimer_OnTick;
        _hoverTimer.Start();
        Loaded += (_, _) => Focus();

        // 디스플레이 구성(주모니터 변경, 해상도 변경 등)이 바뀌면 저장된 모니터 기준으로 재배치
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
    }

    private void OverlayWindow_OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // 이동 잠금 상태에서는 조정 불가
        if (_isInteractionLocked) return;

        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        int delta = shift ? 10 : 1;
        bool handled = false;

        if (ctrl)
        {
            // 크기 조절
            switch (e.Key)
            {
                case Key.Left:
                    Width = Math.Max(20, Width - delta);
                    handled = true;
                    break;
                case Key.Right:
                    Width = Width + delta;
                    handled = true;
                    break;
                case Key.Up:
                    Height = Math.Max(20, Height - delta);
                    handled = true;
                    break;
                case Key.Down:
                    Height = Height + delta;
                    handled = true;
                    break;
            }
        }
        else
        {
            // 위치 조절
            switch (e.Key)
            {
                case Key.Left:
                    Left = Left - delta;
                    handled = true;
                    break;
                case Key.Right:
                    Left = Left + delta;
                    handled = true;
                    break;
                case Key.Up:
                    Top = Top - delta;
                    handled = true;
                    break;
                case Key.Down:
                    Top = Top + delta;
                    handled = true;
                    break;
            }
        }
        if (handled)
        {
            e.Handled = true;
            UpdateAnchorFromCurrentBounds();
        }
    }

    public void ApplyConfig(OverlayConfig config)
    {
        Topmost = config.IsLocked;
        _baseOpacity = config.OverlayOpacity;
        _hoverOpacity = Math.Clamp(config.HoverOpacity, 0d, 1d);
        OverlaySurface.Opacity = config.OverlayOpacity;
        OverlaySurface.Background = CreateBrush(config);

        UpdateInteractionMode(config.IsLocked);
        EnsureTopmost();
    }

    public void ApplyAnchorOrCenter(OverlayAnchor? anchor, double fallbackWidthDip, double fallbackHeightDip, bool centerIfNoAnchor)
    {
        if (anchor is not null)
        {
            PositionToAnchor(anchor);
            return;
        }

        Width = fallbackWidthDip;
        Height = fallbackHeightDip;
        if (centerIfNoAnchor)
        {
            Left = Math.Max(0, (SystemParameters.PrimaryScreenWidth - Width) / 2);
            Top = Math.Max(0, (SystemParameters.PrimaryScreenHeight - Height) / 2);
        }
        UpdateAnchorFromCurrentBounds();
    }

    public void ResetToPrimaryCenter()
    {
        if (_windowHandle == IntPtr.Zero) return;

        var primary = WinForms.Screen.PrimaryScreen;
        if (primary is null) return;

        const int defaultPhysW = 800;
        const int defaultPhysH = 600;
        var w = Math.Min(primary.WorkingArea.Width, defaultPhysW);
        var h = Math.Min(primary.WorkingArea.Height, defaultPhysH);
        var x = primary.WorkingArea.X + Math.Max(0, (primary.WorkingArea.Width - w) / 2);
        var y = primary.WorkingArea.Y + Math.Max(0, (primary.WorkingArea.Height - h) / 2);

        SetWindowPos(_windowHandle, IntPtr.Zero, x, y, w, h, SwpNoZOrder | SwpNoActivate);
        UpdateAnchorFromCurrentBounds();
    }

    private void PositionToAnchor(OverlayAnchor anchor)
    {
        if (_windowHandle == IntPtr.Zero) return;

        var screen = ResolveScreen(anchor.DeviceName);
        var sameMonitor = string.Equals(screen.DeviceName, anchor.DeviceName, StringComparison.OrdinalIgnoreCase);
        var w = Math.Max(120, anchor.PhysicalWidth);
        var h = Math.Max(120, anchor.PhysicalHeight);

        int x, y;
        if (sameMonitor)
        {
            x = screen.WorkingArea.X + anchor.OffsetX;
            y = screen.WorkingArea.Y + anchor.OffsetY;
        }
        else
        {
            // 저장된 모니터가 사라졌으면 주모니터 작업영역 중앙으로 폴백
            x = screen.WorkingArea.X + Math.Max(0, (screen.WorkingArea.Width - w) / 2);
            y = screen.WorkingArea.Y + Math.Max(0, (screen.WorkingArea.Height - h) / 2);
        }

        SetWindowPos(_windowHandle, IntPtr.Zero, x, y, w, h, SwpNoZOrder | SwpNoActivate);
        UpdateAnchorFromCurrentBounds();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        // 디스플레이 변경 직후 OS의 정리 동작이 끝난 뒤에 다시 anchor 위치로 복원.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_anchor is null) return;
            PositionToAnchor(_anchor);
        }), DispatcherPriority.Background);
    }

    private void UpdateAnchorFromCurrentBounds()
    {
        if (_windowHandle == IntPtr.Zero) return;
        if (!GetWindowRect(_windowHandle, out var rect)) return;

        var screen = WinForms.Screen.FromHandle(_windowHandle);
        var newAnchor = new OverlayAnchor(
            DeviceName: screen.DeviceName,
            OffsetX: rect.Left - screen.WorkingArea.X,
            OffsetY: rect.Top - screen.WorkingArea.Y,
            PhysicalWidth: rect.Right - rect.Left,
            PhysicalHeight: rect.Bottom - rect.Top);

        if (newAnchor.Equals(_anchor)) return;
        _anchor = newAnchor;
        AnchorChanged?.Invoke(this, newAnchor);
    }

    private static WinForms.Screen ResolveScreen(string deviceName)
    {
        if (!string.IsNullOrEmpty(deviceName))
        {
            foreach (var s in WinForms.Screen.AllScreens)
            {
                if (string.Equals(s.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase))
                    return s;
            }
        }
        return WinForms.Screen.PrimaryScreen ?? WinForms.Screen.AllScreens[0];
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _windowHandle = new WindowInteropHelper(this).Handle;

        ApplyWindowStyles();

        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(WndProc);
        }
    }

    private MediaBrush CreateBrush(OverlayConfig config)
    {
        return config.Mode switch
        {
            OverlayMode.Image => CreateImageBrush(config.ImagePath, config.ImageFitToOverlay),
            OverlayMode.Solid => new SolidColorBrush(config.SolidColor),
            _ => CreatePatternBrush(config.Pattern, config.PatternColor, config.PatternSpacing)
        };
    }

    private static MediaBrush CreateImageBrush(string imagePath, bool fitToOverlay)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
        {
            return new SolidColorBrush(MediaColor.FromRgb(0, 0, 0));
        }

        try
        {
            using var fs = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count > 0)
            {
                var frame = decoder.Frames[0];
                frame.Freeze();
                return new ImageBrush(frame)
                {
                    Stretch = fitToOverlay ? Stretch.Fill : Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                };
            }
        }
        catch
        {
            try
            {
                var fileUri = new Uri(imagePath, UriKind.Absolute);
                var cacheBusterUri = new Uri($"{fileUri.AbsoluteUri}?v={File.GetLastWriteTimeUtc(imagePath).Ticks}", UriKind.Absolute);

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.UriSource = cacheBusterUri;
                bitmap.EndInit();
                bitmap.Freeze();

                return new ImageBrush(bitmap)
                {
                    Stretch = fitToOverlay ? Stretch.Fill : Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                };
            }
            catch
            {
                return new SolidColorBrush(MediaColor.FromRgb(0, 0, 0));
            }
        }

        return new SolidColorBrush(MediaColor.FromRgb(0, 0, 0));
    }

    private static MediaBrush CreatePatternBrush(PatternKind pattern, MediaColor color, double spacing)
    {
        var group = new DrawingGroup();
        var strokeThickness = Math.Clamp(3.8 - (spacing * 0.08), 1.8, 3.6);
        var drawing = new GeometryDrawing
        {
            Pen = new System.Windows.Media.Pen(new SolidColorBrush(color), strokeThickness)
        };

        var geometry = new GeometryGroup();
        var tile = Math.Clamp(spacing, 2, 24);

        switch (pattern)
        {
            case PatternKind.Horizontal:
                geometry.Children.Add(new LineGeometry(new System.Windows.Point(0, 2), new System.Windows.Point(tile, 2)));
                break;
            case PatternKind.Vertical:
                geometry.Children.Add(new LineGeometry(new System.Windows.Point(2, 0), new System.Windows.Point(2, tile)));
                break;
            case PatternKind.Grid:
                geometry.Children.Add(new LineGeometry(new System.Windows.Point(0, 2), new System.Windows.Point(tile, 2)));
                geometry.Children.Add(new LineGeometry(new System.Windows.Point(2, 0), new System.Windows.Point(2, tile)));
                break;
            default:
                geometry.Children.Add(new LineGeometry(new System.Windows.Point(0, tile), new System.Windows.Point(tile, 0)));
                geometry.Children.Add(new LineGeometry(new System.Windows.Point(-tile / 2, tile / 2), new System.Windows.Point(tile / 2, -tile / 2)));
                break;
        }

        drawing.Geometry = geometry;
        group.Children.Add(drawing);

        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, tile, tile),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, tile, tile),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None
        };

        brush.Freeze();
        return brush;
    }

    private void UpdateInteractionMode(bool isLocked)
    {
        if (_windowHandle == IntPtr.Zero)
        {
            return;
        }

        _isInteractionLocked = isLocked;
        MoveHandle.Visibility = isLocked ? Visibility.Collapsed : Visibility.Visible;
        OverlaySurface.BorderThickness = isLocked ? new Thickness(0) : new Thickness(5);
        OverlaySurface.BorderBrush = isLocked ? System.Windows.Media.Brushes.Transparent : new SolidColorBrush(MediaColor.FromArgb(230, 255, 255, 255));

        ApplyWindowStyles();
    }

    private void ApplyWindowStyles()
    {
        if (_windowHandle == IntPtr.Zero)
        {
            return;
        }

        var style = GetWindowLongPtr(_windowHandle, GwlExStyle).ToInt64();
        style |= WsExToolWindow;
        style |= WsExNoActivate;
        style &= ~WsExAppWindow;

        if (_isInteractionLocked)
        {
            style |= WsExTransparent;
        }
        else
        {
            style &= ~WsExTransparent;
        }

        SetWindowLongPtr(_windowHandle, GwlExStyle, new IntPtr(style));
        var insertAfter = Topmost ? HWND_TOPMOST : HWND_NOTOPMOST;
        SetWindowPos(_windowHandle, insertAfter, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpFrameChanged);
    }

    private void HoverTimer_OnTick(object? sender, EventArgs e)
    {
        RefreshTopmostIfNeeded();

        if (!IsVisible || !_isInteractionLocked)
        {
            if (_isHoverFaded)
            {
                _isHoverFaded = false;
                OverlaySurface.Opacity = _baseOpacity;
            }

            return;
        }

        if (!GetCursorPos(out var cursor))
        {
            return;
        }

        if (!GetWindowRect(_windowHandle, out var rect))
        {
            return;
        }

        var isHovering = cursor.X >= rect.Left && cursor.X <= rect.Right && cursor.Y >= rect.Top && cursor.Y <= rect.Bottom;
        if (isHovering && !_isHoverFaded)
        {
            _isHoverFaded = true;
            OverlaySurface.Opacity = _hoverOpacity;
            return;
        }

        if (!isHovering && _isHoverFaded)
        {
            _isHoverFaded = false;
            OverlaySurface.Opacity = _baseOpacity;
        }
    }

    private void RefreshTopmostIfNeeded()
    {
        if (!IsVisible || _windowHandle == IntPtr.Zero || !_isInteractionLocked)
        {
            return;
        }

        var nowUtc = DateTime.UtcNow;
        if (nowUtc < _nextTopmostRefreshAtUtc)
        {
            return;
        }

        _nextTopmostRefreshAtUtc = nowUtc.AddMilliseconds(700);
        EnsureTopmost();
    }

    private void EnsureTopmost()
    {
        if (_windowHandle == IntPtr.Zero)
        {
            return;
        }

        if (!_isInteractionLocked)
        {
            if (Topmost)
            {
                Topmost = false;
            }

            SetWindowPos(_windowHandle, HWND_NOTOPMOST, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
            return;
        }

        if (!Topmost)
        {
            Topmost = true;
        }

        SetWindowPos(_windowHandle, HWND_TOPMOST, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmExitSizeMove)
        {
            // 사용자가 드래그/리사이즈를 마친 시점에만 anchor를 갱신.
            // (디스플레이 변경 중간 상태에서 잘못 캡처되는 걸 막기 위해 OnLocationChanged에서는 캡처하지 않음)
            UpdateAnchorFromCurrentBounds();
            return IntPtr.Zero;
        }

        if (msg == WmMouseActivate)
        {
            handled = true;
            return new IntPtr(_isInteractionLocked ? MaNoActivate : MaActivate);
        }

        if (msg != WmNchittest || _isInteractionLocked)
        {
            return IntPtr.Zero;
        }

        if (!GetWindowRect(hwnd, out var rect))
        {
            return IntPtr.Zero;
        }

        var x = GetXFromLParam(lParam);
        var y = GetYFromLParam(lParam);

        var onLeft = x >= rect.Left && x < rect.Left + ResizeBorder;
        var onRight = x <= rect.Right && x > rect.Right - ResizeBorder;
        var onTop = y >= rect.Top && y < rect.Top + ResizeBorder;
        var onBottom = y <= rect.Bottom && y > rect.Bottom - ResizeBorder;

        if (onTop && onLeft)
        {
            handled = true;
            return new IntPtr(HtTopLeft);
        }

        if (onTop && onRight)
        {
            handled = true;
            return new IntPtr(HtTopRight);
        }

        if (onBottom && onLeft)
        {
            handled = true;
            return new IntPtr(HtBottomLeft);
        }

        if (onBottom && onRight)
        {
            handled = true;
            return new IntPtr(HtBottomRight);
        }

        if (onLeft)
        {
            handled = true;
            return new IntPtr(HtLeft);
        }

        if (onRight)
        {
            handled = true;
            return new IntPtr(HtRight);
        }

        if (onTop)
        {
            handled = true;
            return new IntPtr(HtTop);
        }

        if (onBottom)
        {
            handled = true;
            return new IntPtr(HtBottom);
        }

        var inMoveHandle = y >= rect.Top + ResizeBorder && y <= rect.Top + ResizeBorder + MoveHandleHeight;
        if (inMoveHandle)
        {
            handled = true;
            return new IntPtr(HtCaption);
        }

        handled = true;
        return new IntPtr(HtClient);
    }

    private static int GetXFromLParam(IntPtr lParam)
    {
        return unchecked((short)(long)lParam);
    }

    private static int GetYFromLParam(IntPtr lParam)
    {
        return unchecked((short)(((long)lParam >> 16) & 0xFFFF));
    }

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x20L;
    private const long WsExToolWindow = 0x80L;
    private const long WsExNoActivate = 0x08000000L;
    private const long WsExAppWindow = 0x00040000L;
    private const int WmNchittest = 0x0084;
    private const int WmMouseActivate = 0x0021;
    private const int WmExitSizeMove = 0x0232;
    private const int MaActivate = 1;
    private const int MaNoActivate = 3;
    private const int HtClient = 1;
    private const int HtCaption = 2;
    private const int HtLeft = 10;
    private const int HtRight = 11;
    private const int HtTop = 12;
    private const int HtTopLeft = 13;
    private const int HtTopRight = 14;
    private const int HtBottom = 15;
    private const int HtBottomLeft = 16;
    private const int HtBottomRight = 17;
    private const int ResizeBorder = 22;
    private const int MoveHandleHeight = 34;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpFrameChanged = 0x0020;
    private const uint SwpNoActivate = 0x0010;
    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

    private static IntPtr GetWindowLongPtr(IntPtr hWnd, int index)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(hWnd, index)
            : new IntPtr(GetWindowLong32(hWnd, index));
    }

    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value)
    {
        return IntPtr.Size == 8
            ? SetWindowLongPtr64(hWnd, index, value)
            : new IntPtr(SetWindowLong32(hWnd, index, value.ToInt32()));
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int index, int value);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RectNative lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out PointNative lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    private struct RectNative
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointNative
    {
        public int X;
        public int Y;
    }
}
