namespace ManiSkyAI.Core.Models;

public sealed record ThemePalette(
    string Name,
    string Background,
    string Surface,
    string SurfaceElevated,
    string Border,
    string Accent,
    string AccentSecondary,
    string TextPrimary,
    string TextMuted,
    string UserBubble,
    string AssistantBubble,
    string Success,
    string Warning,
    string Danger
)
{
    public static ThemePalette Get(AppTheme theme) => theme switch
    {
        AppTheme.EmeraldMatrix => new ThemePalette(
            "Emerald Matrix", "#06110d", "#0c1d16", "#122b21", "#1e4b3a",
            "#10f5a0", "#06b6d4", "#ecfdf5", "#94b8a8",
            "#0f3f2e", "#10241c", "#22c55e", "#f59e0b", "#ef4444"),
        AppTheme.RoyalViolet => new ThemePalette(
            "Royal Violet", "#0b0718", "#150e2b", "#1f163d", "#3d2d70",
            "#a855f7", "#38bdf8", "#f5f3ff", "#b3a5d1",
            "#321e66", "#1a1333", "#22c55e", "#f59e0b", "#f43f5e"),
        _ => new ThemePalette(
            "Cyber Cyan", "#060b16", "#0d1526", "#142038", "#1e3a5f",
            "#00e5ff", "#8b5cf6", "#f0f9ff", "#94a3b8",
            "#0c3d5e", "#111c33", "#22c55e", "#f59e0b", "#ef4444")
    };
}
