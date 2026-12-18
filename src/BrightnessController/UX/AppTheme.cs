using System.Drawing;

namespace BrightnessController.UX;

public static class AppTheme
{
    public static readonly Color Surface = ColorTranslator.FromHtml("#111827");
    public static readonly Color SurfaceElevated = ColorTranslator.FromHtml("#1F2937");
    public static readonly Color Border = ColorTranslator.FromHtml("#374151");
    public static readonly Color Text = ColorTranslator.FromHtml("#F9FAFB");
    public static readonly Color MutedText = ColorTranslator.FromHtml("#9CA3AF");
    public static readonly Color Accent = ColorTranslator.FromHtml("#22C55E");
    public static readonly Color AccentHover = ColorTranslator.FromHtml("#16A34A");
    public static readonly Font HeadingFont = new("Segoe UI Semibold", 18f, FontStyle.Bold);
    public static readonly Font BodyFont = new("Segoe UI", 9f, FontStyle.Regular);
}
