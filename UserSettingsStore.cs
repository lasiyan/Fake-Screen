using Microsoft.Win32;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace FakeScreen;

internal sealed class UserSettings
{
    public int ModeIndex { get; set; } = 0;
    public int PatternIndex { get; set; } = 3;
    public int OpacityPercent { get; set; } = 80;
    public int HoverOpacityPercent { get; set; } = 6;
    public int PatternSpacing { get; set; } = 4;
    public string ImagePath { get; set; } = string.Empty;
    public bool ImageFitToOverlay { get; set; } = false;
    public MediaColor PatternColor { get; set; } = MediaColor.FromRgb(17, 24, 39);
    public MediaColor SolidColor { get; set; } = MediaColor.FromRgb(0, 0, 0);

    // 가리개 위치/크기는 "어느 모니터의 어느 위치에" 라는 모니터 상대 좌표로 저장.
    // 주모니터가 바뀌어도 같은 물리 픽셀 위치가 유지된다.
    public string LastMonitorDeviceName { get; set; } = string.Empty;
    public int LastMonitorOffsetX { get; set; } = 0;
    public int LastMonitorOffsetY { get; set; } = 0;
    public int LastPhysicalWidth { get; set; } = 0;
    public int LastPhysicalHeight { get; set; } = 0;
}

internal static class UserSettingsStore
{
    private const string RegistryPath = @"Software\FakeScreen";

    public static UserSettings Load()
    {
        var settings = new UserSettings();

        using var key = Registry.CurrentUser.OpenSubKey(RegistryPath);
        if (key is null)
        {
            return settings;
        }

        settings.ModeIndex = ReadInt(key, nameof(UserSettings.ModeIndex), settings.ModeIndex, 0, 2);
        settings.PatternIndex = ReadInt(key, nameof(UserSettings.PatternIndex), settings.PatternIndex, 0, 3);
        settings.OpacityPercent = ReadInt(key, nameof(UserSettings.OpacityPercent), settings.OpacityPercent, 5, 100);
        settings.HoverOpacityPercent = ReadInt(key, nameof(UserSettings.HoverOpacityPercent), settings.HoverOpacityPercent, 0, 100);
        settings.PatternSpacing = ReadInt(key, nameof(UserSettings.PatternSpacing), settings.PatternSpacing, 2, 24);
        settings.ImagePath = ReadString(key, nameof(UserSettings.ImagePath), settings.ImagePath);
        settings.ImageFitToOverlay = ReadBool(key, nameof(UserSettings.ImageFitToOverlay), settings.ImageFitToOverlay);
        settings.PatternColor = ReadColor(key, nameof(UserSettings.PatternColor), settings.PatternColor);
        settings.SolidColor = ReadColor(key, nameof(UserSettings.SolidColor), settings.SolidColor);
        settings.LastMonitorDeviceName = ReadString(key, nameof(UserSettings.LastMonitorDeviceName), settings.LastMonitorDeviceName);
        settings.LastMonitorOffsetX = ReadInt(key, nameof(UserSettings.LastMonitorOffsetX), settings.LastMonitorOffsetX, -100000, 100000);
        settings.LastMonitorOffsetY = ReadInt(key, nameof(UserSettings.LastMonitorOffsetY), settings.LastMonitorOffsetY, -100000, 100000);
        settings.LastPhysicalWidth = ReadInt(key, nameof(UserSettings.LastPhysicalWidth), settings.LastPhysicalWidth, 0, 100000);
        settings.LastPhysicalHeight = ReadInt(key, nameof(UserSettings.LastPhysicalHeight), settings.LastPhysicalHeight, 0, 100000);

        return settings;
    }

    public static void Save(UserSettings settings)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RegistryPath);
        key?.SetValue(nameof(UserSettings.ModeIndex), settings.ModeIndex, RegistryValueKind.DWord);
        key?.SetValue(nameof(UserSettings.PatternIndex), settings.PatternIndex, RegistryValueKind.DWord);
        key?.SetValue(nameof(UserSettings.OpacityPercent), settings.OpacityPercent, RegistryValueKind.DWord);
        key?.SetValue(nameof(UserSettings.HoverOpacityPercent), settings.HoverOpacityPercent, RegistryValueKind.DWord);
        key?.SetValue(nameof(UserSettings.PatternSpacing), settings.PatternSpacing, RegistryValueKind.DWord);
        key?.SetValue(nameof(UserSettings.ImagePath), settings.ImagePath ?? string.Empty, RegistryValueKind.String);
        key?.SetValue(nameof(UserSettings.ImageFitToOverlay), settings.ImageFitToOverlay ? 1 : 0, RegistryValueKind.DWord);
        key?.SetValue(nameof(UserSettings.PatternColor), ColorToHex(settings.PatternColor), RegistryValueKind.String);
        key?.SetValue(nameof(UserSettings.SolidColor), ColorToHex(settings.SolidColor), RegistryValueKind.String);
        key?.SetValue(nameof(UserSettings.LastMonitorDeviceName), settings.LastMonitorDeviceName ?? string.Empty, RegistryValueKind.String);
        key?.SetValue(nameof(UserSettings.LastMonitorOffsetX), settings.LastMonitorOffsetX, RegistryValueKind.DWord);
        key?.SetValue(nameof(UserSettings.LastMonitorOffsetY), settings.LastMonitorOffsetY, RegistryValueKind.DWord);
        key?.SetValue(nameof(UserSettings.LastPhysicalWidth), settings.LastPhysicalWidth, RegistryValueKind.DWord);
        key?.SetValue(nameof(UserSettings.LastPhysicalHeight), settings.LastPhysicalHeight, RegistryValueKind.DWord);
    }

    public static void ClearOverlayPosition()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RegistryPath);
        if (key is null) return;

        DeleteIfExists(key, nameof(UserSettings.LastMonitorDeviceName));
        DeleteIfExists(key, nameof(UserSettings.LastMonitorOffsetX));
        DeleteIfExists(key, nameof(UserSettings.LastMonitorOffsetY));
        DeleteIfExists(key, nameof(UserSettings.LastPhysicalWidth));
        DeleteIfExists(key, nameof(UserSettings.LastPhysicalHeight));

        // 이전 버전의 절대 좌표 필드도 같이 정리 (있는 경우)
        DeleteIfExists(key, "LastLeft");
        DeleteIfExists(key, "LastTop");
        DeleteIfExists(key, "LastWidth");
        DeleteIfExists(key, "LastHeight");
    }

    private static void DeleteIfExists(RegistryKey key, string name)
    {
        try { key.DeleteValue(name); } catch { }
    }

    private static int ReadInt(RegistryKey key, string name, int fallback, int min, int max)
    {
        var raw = key.GetValue(name)?.ToString();
        if (!int.TryParse(raw, out var value))
        {
            return fallback;
        }

        return int.Clamp(value, min, max);
    }

    private static string ReadString(RegistryKey key, string name, string fallback)
    {
        return key.GetValue(name)?.ToString() ?? fallback;
    }

    private static bool ReadBool(RegistryKey key, string name, bool fallback)
    {
        var raw = key.GetValue(name)?.ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        if (int.TryParse(raw, out var intValue))
        {
            return intValue != 0;
        }

        return bool.TryParse(raw, out var boolValue) ? boolValue : fallback;
    }

    private static MediaColor ReadColor(RegistryKey key, string name, MediaColor fallback)
    {
        var raw = key.GetValue(name)?.ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        try
        {
            var value = System.Windows.Media.ColorConverter.ConvertFromString(raw);
            return value is MediaColor color ? color : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static string ColorToHex(MediaColor color)
    {
        return $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
    }
}
