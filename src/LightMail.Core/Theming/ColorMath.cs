namespace LightMail.Core.Theming;

public readonly record struct HsvColor(double Hue, double Saturation, double Value, byte Alpha = 255);

public readonly record struct RgbaColor(byte A, byte R, byte G, byte B);

public static class ColorMath
{
    public static bool TryParseHex(string? hex, out RgbaColor color)
    {
        color = new RgbaColor(255, 76, 194, 255);
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        var s = hex.Trim();
        if (s.StartsWith('#'))
        {
            s = s[1..];
        }

        try
        {
            if (s.Length == 3)
            {
                var r = Convert.ToByte($"{s[0]}{s[0]}", 16);
                var g = Convert.ToByte($"{s[1]}{s[1]}", 16);
                var b = Convert.ToByte($"{s[2]}{s[2]}", 16);
                color = new RgbaColor(255, r, g, b);
                return true;
            }

            if (s.Length == 6)
            {
                var r = Convert.ToByte(s[0..2], 16);
                var g = Convert.ToByte(s[2..4], 16);
                var b = Convert.ToByte(s[4..6], 16);
                color = new RgbaColor(255, r, g, b);
                return true;
            }

            if (s.Length == 8)
            {
                var a = Convert.ToByte(s[0..2], 16);
                var r = Convert.ToByte(s[2..4], 16);
                var g = Convert.ToByte(s[4..6], 16);
                var b = Convert.ToByte(s[6..8], 16);
                color = new RgbaColor(a, r, g, b);
                return true;
            }
        }
        catch
        {
            // Invalid hex characters.
        }

        return false;
    }

    public static string ToHex(RgbaColor color, bool includeAlphaWhenOpaque = false) =>
        color.A < 255 || includeAlphaWhenOpaque
            ? $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}"
            : $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static HsvColor RgbToHsv(RgbaColor rgba)
    {
        var r = rgba.R / 255.0;
        var g = rgba.G / 255.0;
        var b = rgba.B / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        double h = 0;
        if (delta > 1e-6)
        {
            if (Math.Abs(max - r) < 1e-6)
            {
                h = 60.0 * (((g - b) / delta) % 6.0);
            }
            else if (Math.Abs(max - g) < 1e-6)
            {
                h = 60.0 * (((b - r) / delta) + 2.0);
            }
            else
            {
                h = 60.0 * (((r - g) / delta) + 4.0);
            }
        }

        if (h < 0)
        {
            h += 360.0;
        }

        var s = max <= 1e-6 ? 0.0 : delta / max;
        return new HsvColor(h, s, max, rgba.A);
    }

    public static RgbaColor HsvToRgb(HsvColor hsv)
    {
        var h = ((hsv.Hue % 360.0) + 360.0) % 360.0;
        var s = Math.Clamp(hsv.Saturation, 0.0, 1.0);
        var v = Math.Clamp(hsv.Value, 0.0, 1.0);

        var c = v * s;
        var x = c * (1.0 - Math.Abs((h / 60.0 % 2.0) - 1.0));
        var m = v - c;

        var (r1, g1, b1) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        return new RgbaColor(
            hsv.Alpha,
            (byte)Math.Round((r1 + m) * 255.0),
            (byte)Math.Round((g1 + m) * 255.0),
            (byte)Math.Round((b1 + m) * 255.0));
    }
}
