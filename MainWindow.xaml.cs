using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Drawing = System.Drawing;
using DrawingIcon = System.Drawing.Icon;
using MediaColor = System.Windows.Media.Color;
using WpfOpenFileDialog = Microsoft.Win32.OpenFileDialog;
using WinForms = System.Windows.Forms;

namespace FakeScreen;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private OverlayWindow? _overlayWindow;
    private readonly WinForms.NotifyIcon _trayIcon;
    private bool _isShuttingDown;
    private bool _isOverlayLocked;
    private bool _isInitializingSettings;
    private UserSettings _settings = new();

    private MediaColor _patternColor = MediaColor.FromRgb(17, 24, 39);
    private MediaColor _solidColor = MediaColor.FromRgb(0, 0, 0);

    public MainWindow()
    {
        InitializeComponent();

        _trayIcon = CreateTrayIcon();
        StateChanged += MainWindow_OnStateChanged;
        _settings = UserSettingsStore.Load();
        InitializeDefaults();
        UpdateCreateOverlayButtonText();
    }

    private void InitializeDefaults()
    {
        _isInitializingSettings = true;

        ModeComboBox.SelectedIndex = _settings.ModeIndex is >= 0 and <= 2 ? _settings.ModeIndex : 0;
        PatternComboBox.SelectedIndex = _settings.PatternIndex is >= 0 and <= 3 ? _settings.PatternIndex : 0;
        OpacitySlider.Value = _settings.OpacityPercent;
        HoverOpacitySlider.Value = _settings.HoverOpacityPercent;
        PatternDensitySlider.Value = _settings.PatternSpacing;
        ImagePathTextBox.Text = _settings.ImagePath;
        ImageFitCheckBox.IsChecked = _settings.ImageFitToOverlay;
        _patternColor = _settings.PatternColor;
        _solidColor = _settings.SolidColor;

        UpdateModePanels();
        UpdatePatternDensityUi();
        UpdateColorPreviews();
        if (PatternComboBox.SelectedIndex < 0)
        {
            PatternComboBox.SelectedIndex = 0;
        }

        OpacityValueText.Text = $"{(int)OpacitySlider.Value}%";
        HoverOpacityValueText.Text = $"{(int)HoverOpacitySlider.Value}%";
        PatternDensityValueText.Text = ((int)PatternDensitySlider.Value).ToString();

        _isInitializingSettings = false;
    }

    private WinForms.NotifyIcon CreateTrayIcon()
    {
        var trayIcon = LoadTrayIcon();
        var tray = new WinForms.NotifyIcon
        {
            Text = "FakeScreen",
            Icon = trayIcon,
            Visible = true
        };

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("설정창 열기", null, (_, _) => RestoreMainWindow());
        menu.Items.Add("가리개 표시/숨기기", null, (_, _) => ToggleOverlayVisibility());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("종료", null, (_, _) => ExitApplication());

        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => RestoreMainWindow();
        return tray;
    }

    private static DrawingIcon LoadTrayIcon()
    {
        try
        {
            var resourceInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/FakeScreen.ico"));
            if (resourceInfo is not null)
            {
                using var stream = resourceInfo.Stream;
                return new DrawingIcon(stream);
            }
        }
        catch
        {
        }

        return Drawing.SystemIcons.Application;
    }

    public void RestoreMainWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Topmost = true;
        Topmost = false;
        Activate();
        Focus();
    }

    private void ExitApplication()
    {
        _isShuttingDown = true;
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _overlayWindow?.Close();
        Close();
    }

    private void ToggleOverlayVisibility()
    {
        if (_overlayWindow is { IsVisible: true })
        {
            _overlayWindow.Hide();
            return;
        }

        if (!TryBuildConfig(out var config, out var message, isLocked: _isOverlayLocked))
        {
            System.Windows.MessageBox.Show(message, "FakeScreen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        EnsureOverlayWindow();
        if (_overlayWindow!.IsVisible)
        {
            config = new OverlayConfig
            {
                Mode = config.Mode,
                Pattern = config.Pattern,
                PatternColor = config.PatternColor,
                SolidColor = config.SolidColor,
                ImagePath = config.ImagePath,
                OverlayOpacity = config.OverlayOpacity,
                HoverOpacity = config.HoverOpacity,
                PatternSpacing = config.PatternSpacing,
                ImageFitToOverlay = config.ImageFitToOverlay,
                Width = _overlayWindow.Width,
                Height = _overlayWindow.Height,
                IsLocked = config.IsLocked
            };
        }

        _overlayWindow.ApplyConfig(config, centerIfFirstShow: false, restoreBounds: GetSavedOverlayBounds());
        _overlayWindow.Show();
    }

    private void EnsureOverlayWindow()
    {
        if (_overlayWindow is { IsLoaded: true })
        {
            return;
        }

        _overlayWindow = new OverlayWindow();
        _overlayWindow.Closed += (_, _) =>
        {
            _overlayWindow = null;
            _isOverlayLocked = false;
            UpdateCreateOverlayButtonText();
        };
        _overlayWindow.BoundsChanged += OverlayWindow_OnBoundsChanged;
        UpdateCreateOverlayButtonText();
    }

    private Rect? GetSavedOverlayBounds()
    {
        if (_settings.LastWidth < 120 || _settings.LastHeight < 120)
        {
            return null;
        }

        return new Rect(_settings.LastLeft, _settings.LastTop, _settings.LastWidth, _settings.LastHeight);
    }

    private void OverlayWindow_OnBoundsChanged(object? sender, Rect bounds)
    {
        _settings.LastLeft = bounds.Left;
        _settings.LastTop = bounds.Top;
        _settings.LastWidth = bounds.Width;
        _settings.LastHeight = bounds.Height;
        UserSettingsStore.Save(_settings);
    }

    private void UpdateModePanels()
    {
        if (PatternPanel is null || ImagePanel is null || SolidPanel is null)
        {
            return;
        }

        var mode = GetSelectedMode();
        PatternPanel.Visibility = mode == OverlayMode.Pattern ? Visibility.Visible : Visibility.Collapsed;
        ImagePanel.Visibility = mode == OverlayMode.Image ? Visibility.Visible : Visibility.Collapsed;
        SolidPanel.Visibility = mode == OverlayMode.Solid ? Visibility.Visible : Visibility.Collapsed;
        UpdatePatternDensityUi();
    }

    private void UpdatePatternDensityUi()
    {
        if (PatternComboBox is null || PatternDensityPanel is null || PatternDensityValueText is null || PatternDensitySlider is null)
        {
            return;
        }

        var isPatternMode = GetSelectedMode() == OverlayMode.Pattern;
        PatternDensityPanel.Visibility = isPatternMode ? Visibility.Visible : Visibility.Collapsed;
        PatternDensityValueText.Text = ((int)PatternDensitySlider.Value).ToString();
    }

    private void UpdateColorPreviews()
    {
        if (PatternColorPreview is null || SolidColorPreview is null)
        {
            return;
        }

        PatternColorPreview.Background = new SolidColorBrush(_patternColor);
        SolidColorPreview.Background = new SolidColorBrush(_solidColor);
    }

    private OverlayMode GetSelectedMode()
    {
        return ModeComboBox.SelectedIndex switch
        {
            1 => OverlayMode.Image,
            2 => OverlayMode.Solid,
            _ => OverlayMode.Pattern
        };
    }

    private PatternKind GetSelectedPattern()
    {
        return PatternComboBox.SelectedIndex switch
        {
            1 => PatternKind.Vertical,
            2 => PatternKind.Diagonal,
            3 => PatternKind.Grid,
            _ => PatternKind.Horizontal
        };
    }

    private bool TryBuildConfig(out OverlayConfig config, out string message, bool isLocked)
    {
        config = new OverlayConfig();

        var mode = GetSelectedMode();
        var imagePath = ImagePathTextBox.Text.Trim();
        if (mode == OverlayMode.Image && (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath)))
        {
            message = "유효한 이미지 파일을 선택하세요.";
            return false;
        }

        if (mode == OverlayMode.Image && !CanLoadImage(imagePath))
        {
            message = "이미지를 열 수 없습니다. PNG/JPG/BMP 형식을 사용하세요.";
            return false;
        }

        config = new OverlayConfig
        {
            Mode = mode,
            Pattern = GetSelectedPattern(),
            PatternColor = _patternColor,
            SolidColor = _solidColor,
            ImagePath = imagePath,
            ImageFitToOverlay = ImageFitCheckBox.IsChecked == true,
            OverlayOpacity = OpacitySlider.Value / 100d,
            HoverOpacity = HoverOpacitySlider.Value / 100d,
            PatternSpacing = PatternDensitySlider?.Value ?? 14,
            Width = _overlayWindow?.Width is > 0 ? _overlayWindow.Width : 800,
            Height = _overlayWindow?.Height is > 0 ? _overlayWindow.Height : 600,
            IsLocked = isLocked
        };

        message = "";
        return true;
    }

    private void ApplyOverlay(bool lockOverlayAndMinimize)
    {
        _isOverlayLocked = lockOverlayAndMinimize;

        if (!TryBuildConfig(out var config, out var message, isLocked: _isOverlayLocked))
        {
            System.Windows.MessageBox.Show(message, "FakeScreen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        EnsureOverlayWindow();
        var restoreBounds = !_overlayWindow!.IsVisible ? GetSavedOverlayBounds() : null;
        _overlayWindow.ApplyConfig(config, centerIfFirstShow: !_overlayWindow.IsVisible, restoreBounds: restoreBounds);
        _overlayWindow.Show();

        SaveCurrentSettings();
        UpdateCreateOverlayButtonText();
    }

    private void MainWindow_OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized || _isShuttingDown)
        {
            return;
        }

        Hide();
        _trayIcon.BalloonTipTitle = "FakeScreen";
        _trayIcon.BalloonTipText = "설정창이 트레이로 이동되었습니다. 더블클릭으로 복원하세요.";
        _trayIcon.ShowBalloonTip(1500);
    }

    private void UpdateCreateOverlayButtonText()
    {
        if (CreateOverlayButton is null)
        {
            return;
        }

        CreateOverlayButton.Content = _overlayWindow is null ? "가리개 생성" : "가리개 수정";
    }

    private void SaveCurrentSettings()
    {
        if (_isInitializingSettings)
        {
            return;
        }

        if (ModeComboBox is null || PatternComboBox is null || OpacitySlider is null || HoverOpacitySlider is null || PatternDensitySlider is null || ImagePathTextBox is null)
        {
            return;
        }

        _settings.ModeIndex = ModeComboBox.SelectedIndex;
        _settings.PatternIndex = PatternComboBox.SelectedIndex < 0 ? 0 : PatternComboBox.SelectedIndex;
        _settings.OpacityPercent = (int)OpacitySlider.Value;
        _settings.HoverOpacityPercent = (int)HoverOpacitySlider.Value;
        _settings.PatternSpacing = (int)PatternDensitySlider.Value;
        _settings.ImagePath = ImagePathTextBox.Text;
        _settings.ImageFitToOverlay = ImageFitCheckBox.IsChecked == true;
        _settings.PatternColor = _patternColor;
        _settings.SolidColor = _solidColor;

        if (_overlayWindow is not null)
        {
            _settings.LastWidth = _overlayWindow.Width;
            _settings.LastHeight = _overlayWindow.Height;
            _settings.LastLeft = _overlayWindow.Left;
            _settings.LastTop = _overlayWindow.Top;
        }

        UserSettingsStore.Save(_settings);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_isShuttingDown)
        {
            base.OnClosing(e);
            return;
        }

        _isShuttingDown = true;
        SaveCurrentSettings();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();

        if (_overlayWindow is not null)
        {
            _overlayWindow.Close();
            _overlayWindow = null;
        }

        base.OnClosing(e);
    }

    private static MediaColor PickColor(MediaColor current)
    {
        var dialog = new WinForms.ColorDialog
        {
            FullOpen = true,
            Color = Drawing.Color.FromArgb(current.A, current.R, current.G, current.B)
        };

        if (dialog.ShowDialog() != WinForms.DialogResult.OK)
        {
            return current;
        }

        return MediaColor.FromArgb(dialog.Color.A, dialog.Color.R, dialog.Color.G, dialog.Color.B);
    }

    private void ModeComboBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateModePanels();
        SaveCurrentSettings();
        AnySettingChanged(sender, e);
    }

    private void PatternComboBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdatePatternDensityUi();
        SaveCurrentSettings();
        AnySettingChanged(sender, e);
    }

    private void PatternColorButton_OnClick(object sender, RoutedEventArgs e)
    {
        _patternColor = PickColor(_patternColor);
        UpdateColorPreviews();
        SaveCurrentSettings();
        AnySettingChanged(sender, e);
    }

    private void SolidColorButton_OnClick(object sender, RoutedEventArgs e)
    {
        _solidColor = PickColor(_solidColor);
        UpdateColorPreviews();
        SaveCurrentSettings();
        AnySettingChanged(sender, e);
    }

    private void BrowseImageButton_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new WpfOpenFileDialog
        {
            Title = "가리개 이미지 선택",
            Filter = "이미지 파일|*.png;*.jpg;*.jpeg;*.bmp"
        };

        if (dialog.ShowDialog() == true)
        {
            ImagePathTextBox.Text = dialog.FileName;
            SaveCurrentSettings();
            AnySettingChanged(sender, e);
        }
    }

    private void ImageFitCheckBox_OnChanged(object sender, RoutedEventArgs e)
    {
        SaveCurrentSettings();
        AnySettingChanged(sender, e);
    }

    private static bool CanLoadImage(string imagePath)
    {
        try
        {
            using var fs = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                return false;
            }

            var frame = decoder.Frames[0];
            _ = frame.PixelWidth;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void OpacitySlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OpacityValueText is null)
        {
            return;
        }

        OpacityValueText.Text = $"{(int)OpacitySlider.Value}%";
        SaveCurrentSettings();
        AnySettingChanged(sender, e);
    }

    private void HoverOpacitySlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (HoverOpacityValueText is null)
        {
            return;
        }

        HoverOpacityValueText.Text = $"{(int)HoverOpacitySlider.Value}%";
        SaveCurrentSettings();
        AnySettingChanged(sender, e);
    }

    private void PatternDensitySlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (PatternDensityValueText is null)
        {
            return;
        }

        PatternDensityValueText.Text = ((int)PatternDensitySlider.Value).ToString();
        SaveCurrentSettings();
        AnySettingChanged(sender, e);
    }

    private void CreateOverlayButton_OnClick(object sender, RoutedEventArgs e)
    {
        ApplyOverlay(lockOverlayAndMinimize: false);
    }

    private void ApplyButton_OnClick(object sender, RoutedEventArgs e)
    {
        ApplyOverlay(lockOverlayAndMinimize: true);
    }

    private void CloseOverlayButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (_overlayWindow is null)
        {
            System.Windows.MessageBox.Show("실행 중인 가리개가 없습니다.", "FakeScreen", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _overlayWindow.Close();
        _overlayWindow = null;
        _isOverlayLocked = false;
        UpdateCreateOverlayButtonText();
    }

    private void AnySettingChanged(object? sender, RoutedEventArgs e)
    {
        if (_overlayWindow is null || !_overlayWindow.IsVisible)
        {
            return;
        }

        if (_isOverlayLocked)
        {
            return;
        }

        if (!TryBuildConfig(out var config, out _, isLocked: false))
        {
            return;
        }

        _overlayWindow.ApplyConfig(config, centerIfFirstShow: false, restoreBounds: null);
    }
}