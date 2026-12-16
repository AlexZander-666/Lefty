using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Luobi;

internal sealed record Appearance(bool Dark, string Accent, Point[] Outline, double Aspect, bool Ivory = false, bool English = false)
{
    internal static Appearance Default { get; } = new(false, "#202020", Array.Empty<Point>(), 2.15);
    public bool Clay { get; init; }
    internal bool ClayActive => Features.MoldAvailable && Clay;
    public Dictionary<Feature, ClayPlace>? Places { get; init; }

    internal void Validate()
    {
        if ((Dark && Ivory) || Accent is not { Length: 7 } || Accent[0] != '#' ||
            !int.TryParse(Accent.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _) ||
            !double.IsFinite(Aspect) || Aspect is < 0.05 or > 20 ||
            Outline == null || Outline.Length is 1 or 2 or > 1024 || (Clay && Outline.Length == 0) ||
            (Places != null && Places.Any(pair => !Enum.IsDefined(pair.Key) || !pair.Value.Valid)))
            throw new InvalidDataException("配色或轮廓无效，请重新选择。");
        foreach (var p in Outline)
            if (!(p.X >= 0 && p.X <= 1 && p.Y >= 0 && p.Y <= 1))
                throw new InvalidDataException("轮廓超出范围，请重新绘制。");
    }
}

internal static class Palette
{
    internal static void Apply(Window window, Appearance style)
    {
        Ui.Apply(window, style.English);
        // Replacing even an identical brush invalidates WPF dynamic resources
        // throughout the window on first show and language changes.
        void SetBrush(string key, Color color)
        {
            if (window.Resources[key] is SolidColorBrush { IsFrozen: true, Opacity: 1 } current &&
                current.Color == color) return;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            window.Resources[key] = brush;
        }
        void Tone(string key, byte light, byte dark, byte r, byte g, byte b)
        {
            byte value = style.Dark ? dark : light;
            SetBrush(key, style.Ivory
                ? Color.FromRgb(r,g,b) : Color.FromRgb(value,value,value));
        }
        Tone("Paper", 255, 35, 247, 243, 232);
        Tone("Layer", 241, 54, 236, 230, 215);
        Tone("Ink", 32, 244, 48, 45, 38);
        Tone("Secondary", 99, 189, 102, 95, 82);
        Tone("Edge", 183, 104, 186, 174, 148);
        Tone("Stage", 238, 18, 231, 225, 209);
        SetBrush("Hover", style.Dark ? Color.FromArgb(26,255,255,255) : Color.FromArgb(16,0,0,0));
        Color color = Accent(style);
        SetBrush("Accent", color);
        SetBrush("OnAccent", OnAccent(color));
    }

    public static Color Accent(Appearance style) =>
        style.Dark && style.Accent == "#202020" ? Color.FromRgb(241,241,241) :
        style.Ivory && style.Accent == "#202020" ? Color.FromRgb(48,45,38) :
        Color.FromRgb(byte.Parse(style.Accent.AsSpan(1,2), NumberStyles.HexNumber),
                      byte.Parse(style.Accent.AsSpan(3,2), NumberStyles.HexNumber),
                      byte.Parse(style.Accent.AsSpan(5,2), NumberStyles.HexNumber));

    public static Color OnAccent(Color color)
    {
        static double Linear(byte value)
        {
            double n = value / 255d;
            return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4);
        }
        double luminance = .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        return luminance > .179 ? Colors.Black : Colors.White;
    }
}

internal readonly record struct ShapeLayout(double Width, double Height, Rect Content)
{
    internal static Size WorkArea(Window window)
    {
        var scale = VisualTreeHelper.GetDpi(window);
        var bounds = Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle).WorkingArea;
        return new Size(bounds.Width / scale.DpiScaleX, bounds.Height / scale.DpiScaleY);
    }

    internal static ShapeLayout Fit(Appearance style, Size available, bool expanded = false)
    {
        style.Validate();
        var safe = Silhouette.Interior(style.Outline, (expanded ? 1.03 : 2.15) / style.Aspect);
        double width = Math.Floor(Math.Min((style.ClayActive ? 665 : 492) / safe.Width, Math.Min(available.Width - 32,
            (available.Height - 32) * style.Aspect)));
        double height = Math.Floor(width / style.Aspect);
        if (expanded && (width * safe.Width < 370 || height * safe.Height < 245 || width > 980))
            return Fit(style, available);
        if (width * safe.Width < 320 || height * safe.Height < 148)
            throw new InvalidDataException("这个轮廓留给草稿的空间太小，请画得更宽一些或减少凹陷。");
        var content = new Rect(Math.Ceiling(width * safe.X), Math.Ceiling(height * safe.Y),
            Math.Floor(width * safe.Width) - 2, Math.Floor(height * safe.Height) - 2);
        if (style.ClayActive && !expanded) content = ClayLayout.WritingArea(content, style, width, height);
        return new ShapeLayout(width, height, content);
    }
}

internal sealed record AppearanceProfile(Appearance Current, KeyMap? Shortcuts = null)
{
    public bool AutoTranslate { get; init; } = true;
    public AvatarOptions Avatar { get; init; } = new();
    public static AppearanceProfile Default { get; } = new(Appearance.Default);

    public void Validate()
    {
        if (Current == null) throw new InvalidDataException("缺少外观设置。");
        Current.Validate();
        if (Shortcuts is { Valid: false }) throw new InvalidDataException("Invalid shortcuts.");
    }
}

internal static class AppearanceStore
{
    // Only the reader understands v1.1's parked design. Saves use AppearanceProfile.
    private sealed record StoredProfile(Appearance Current, KeyMap? Shortcuts, bool? ProPreview, Appearance? SavedPro, bool? AutoTranslate, AvatarOptions? Avatar);

    internal static string FilePath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Luobi", "appearance.json");

    internal static AppearanceProfile Load(string file)
    {
        try
        {
            using var input = File.OpenRead(file);
            if (input.Length > 256 * 1024) return AppearanceProfile.Default;
            var stored = JsonSerializer.Deserialize<StoredProfile>(input);
            if (stored?.Current == null) return AppearanceProfile.Default;
            var current = stored.Current;
            if (stored.ProPreview == false && stored.SavedPro is { } saved)
                current = current with { Accent = saved.Accent, Outline = saved.Outline, Aspect = saved.Aspect };
            var style = new AppearanceProfile(current, stored.Shortcuts?.UpgradeDefaults())
                { AutoTranslate = stored.AutoTranslate ?? true, Avatar = stored.Avatar?.Normalized() ?? new() };
            style.Validate();
            return style;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            return AppearanceProfile.Default;
        }
    }

    internal static bool Save(string file, AppearanceProfile style)
    {
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            style.Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(style));
            File.Move(temporary, file, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            try { File.Delete(temporary); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }
}
