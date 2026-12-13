using Avalonia.Media;

namespace OpenUI.Avalonia.Styling;

public enum OpenUIThemeMode
{
    Dark,
    Light
}

public sealed class OpenUITheme
{
    public required OpenUIThemeMode Mode { get; init; }

    public required IBrush SurfaceBackground { get; init; }
    public required IBrush CardBackground { get; init; }
    public required IBrush SunkBackground { get; init; }
    public required IBrush BorderBrush { get; init; }
    public required IBrush DividerBrush { get; init; }

    public required IBrush TextPrimary { get; init; }
    public required IBrush TextSecondary { get; init; }
    public required IBrush TextMuted { get; init; }

    public required IBrush Accent { get; init; }
    public required IBrush AccentForeground { get; init; }

    public required IBrush InfoBg { get; init; }
    public required IBrush InfoBorder { get; init; }
    public required IBrush InfoText { get; init; }

    public required IBrush SuccessBg { get; init; }
    public required IBrush SuccessBorder { get; init; }
    public required IBrush SuccessText { get; init; }

    public required IBrush WarningBg { get; init; }
    public required IBrush WarningBorder { get; init; }
    public required IBrush WarningText { get; init; }

    public required IBrush DangerBg { get; init; }
    public required IBrush DangerBorder { get; init; }
    public required IBrush DangerText { get; init; }

    public required IReadOnlyList<Color> ChartPalette { get; init; }

    public static OpenUITheme Dark { get; } = new()
    {
        Mode = OpenUIThemeMode.Dark,
        SurfaceBackground = Brush("#0F1117"),
        CardBackground = Brush("#161A23"),
        SunkBackground = Brush("#1D222E"),
        BorderBrush = Brush("#2A3142"),
        DividerBrush = Brush("#252B3A"),
        TextPrimary = Brush("#F3F4F6"),
        TextSecondary = Brush("#B4BCD0"),
        TextMuted = Brush("#7D859B"),
        Accent = Brush("#3B82F6"),
        AccentForeground = Brush("#FFFFFF"),
        InfoBg = Brush("#13233A"),
        InfoBorder = Brush("#2563EB"),
        InfoText = Brush("#93C5FD"),
        SuccessBg = Brush("#0F2922"),
        SuccessBorder = Brush("#10B981"),
        SuccessText = Brush("#6EE7B7"),
        WarningBg = Brush("#2A1E0C"),
        WarningBorder = Brush("#F59E0B"),
        WarningText = Brush("#FCD34D"),
        DangerBg = Brush("#2D1418"),
        DangerBorder = Brush("#EF4444"),
        DangerText = Brush("#FCA5A5"),
        ChartPalette = new[]
        {
            Color.Parse("#3B82F6"),
            Color.Parse("#10B981"),
            Color.Parse("#F59E0B"),
            Color.Parse("#EF4444"),
            Color.Parse("#8B5CF6"),
            Color.Parse("#06B6D4")
        }
    };

    public static OpenUITheme Light { get; } = new()
    {
        Mode = OpenUIThemeMode.Light,
        SurfaceBackground = Brush("#F8FAFC"),
        CardBackground = Brush("#FFFFFF"),
        SunkBackground = Brush("#F1F5F9"),
        BorderBrush = Brush("#CBD5E1"),
        DividerBrush = Brush("#E2E8F0"),
        TextPrimary = Brush("#0F172A"),
        TextSecondary = Brush("#475569"),
        TextMuted = Brush("#64748B"),
        Accent = Brush("#2563EB"),
        AccentForeground = Brush("#FFFFFF"),
        InfoBg = Brush("#EFF6FF"),
        InfoBorder = Brush("#3B82F6"),
        InfoText = Brush("#1D4ED8"),
        SuccessBg = Brush("#ECFDF5"),
        SuccessBorder = Brush("#10B981"),
        SuccessText = Brush("#047857"),
        WarningBg = Brush("#FFFBEB"),
        WarningBorder = Brush("#F59E0B"),
        WarningText = Brush("#B45309"),
        DangerBg = Brush("#FEF2F2"),
        DangerBorder = Brush("#EF4444"),
        DangerText = Brush("#B91C1C"),
        ChartPalette = new[]
        {
            Color.Parse("#2563EB"),
            Color.Parse("#059669"),
            Color.Parse("#D97706"),
            Color.Parse("#DC2626"),
            Color.Parse("#7C3AED"),
            Color.Parse("#0891B2")
        }
    };

    public static OpenUITheme ForMode(OpenUIThemeMode mode) => mode == OpenUIThemeMode.Light ? Light : Dark;

    public (IBrush Bg, IBrush Border, IBrush Text) Semantic(string? variant) => variant?.ToLowerInvariant() switch
    {
        "success" or "positive" or "ok" => (SuccessBg, SuccessBorder, SuccessText),
        "warning" or "warn" => (WarningBg, WarningBorder, WarningText),
        "danger" or "error" or "critical" or "destructive" => (DangerBg, DangerBorder, DangerText),
        _ => (InfoBg, InfoBorder, InfoText)
    };

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
