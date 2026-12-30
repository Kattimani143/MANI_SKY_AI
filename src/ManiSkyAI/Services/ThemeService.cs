using System.Windows;
using System.Windows.Media;
using ManiSkyAI.Core.Models;

namespace ManiSkyAI.Services;

public static class ThemeService
{
    public static void Apply(AppTheme theme)
    {
        var p = ThemePalette.Get(theme);
        var res = Application.Current.Resources;
        SetBrush(res, "BgBrush", p.Background);
        SetBrush(res, "SurfaceBrush", p.Surface);
        SetBrush(res, "SurfaceElevatedBrush", p.SurfaceElevated);
        SetBrush(res, "BorderBrushTheme", p.Border);
        SetBrush(res, "AccentBrush", p.Accent);
        SetBrush(res, "AccentSecondaryBrush", p.AccentSecondary);
        SetBrush(res, "TextPrimaryBrush", p.TextPrimary);
        SetBrush(res, "TextMutedBrush", p.TextMuted);
        SetBrush(res, "UserBubbleBrush", p.UserBubble);
        SetBrush(res, "AssistantBubbleBrush", p.AssistantBubble);
        SetBrush(res, "SuccessBrush", p.Success);
        SetBrush(res, "WarningBrush", p.Warning);
        SetBrush(res, "DangerBrush", p.Danger);
    }

    private static void SetBrush(ResourceDictionary res, string key, string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        res[key] = new SolidColorBrush(color);
    }
}
