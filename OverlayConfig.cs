using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace FakeScreen;

public enum OverlayMode
{
    Pattern,
    Image,
    Solid
}

public enum PatternKind
{
    Horizontal,
    Vertical,
    Diagonal,
    Grid
}

public sealed class OverlayConfig
{
    public OverlayMode Mode { get; init; }
    public PatternKind Pattern { get; init; }
    public MediaColor PatternColor { get; init; }
    public MediaColor SolidColor { get; init; }
    public string ImagePath { get; init; } = string.Empty;
    public bool ImageFitToOverlay { get; init; }
    public double OverlayOpacity { get; init; } = 0.65;
    public double HoverOpacity { get; init; } = 0.06;
    public double PatternSpacing { get; init; } = 4;
    public double Width { get; init; } = 800;
    public double Height { get; init; } = 600;
    public bool IsLocked { get; init; }
}

public sealed record OverlayAnchor(string DeviceName, int OffsetX, int OffsetY, int PhysicalWidth, int PhysicalHeight);
