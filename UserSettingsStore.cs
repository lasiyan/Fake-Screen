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
    public double LastWidth { get; set; } = 800;
    public double LastHeight { get; set; } = 600;
    public double LastLeft { get; set; } = 120;
    public double LastTop { get; set; } = 120;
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
        settings.LastWidth = ReadDouble(key, nameof(UserSettings.LastWidth), settings.LastWidth, 120, 10000);
        settings.LastHeight = ReadDouble(key, nameof(UserSettings.LastHeight), settings.LastHeight, 120, 10000);
        settings.LastLeft = ReadDouble(key, nameof(UserSettings.LastLeft), settings.LastLeft, -10000, 10000);
        settings.LastTop = ReadDouble(key, nameof(UserSettings.LastTop), settings.LastTop, -10000, 10000);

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
        key?.SetValue(nameof(UserSettings.LastWidth), settings.LastWidth.ToString(System.Globalization.CultureInfo.InvariantCulture), RegistryValueKind.String);
        key?.SetValue(nameof(UserSettings.LastHeight), settings.LastHeight.ToString(System.Globalization.CultureInfo.InvariantCulture), RegistryValueKind.String);
        key?.SetValue(nameof(UserSettings.LastLeft), settings.LastLeft.ToString(System.Globalization.CultureInfo.InvariantCulture), RegistryValueKind.String);
        key?.SetValue(nameof(UserSettings.LastTop), settings.LastTop.ToString(System.Globalization.CultureInfo.InvariantCulture), RegistryValueKind.String);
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

    private static double ReadDouble(RegistryKey key, string name, double fallback, double min, double max)
    {
        var raw = key.GetValue(name)?.ToString();
        if (!double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            return fallback;
        }

        return Math.Clamp(value, min, max);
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
