using System;
using Avalonia.Media;

namespace ClassIsland.AutoContrast;

/// <summary>
/// 颜色计算工具：相对亮度、对比度、叠加、推移、饱和度。
/// </summary>
/// <remarks>
/// 亮度用的是 WCAG 2.1 的定义（sRGB 先线性化再加权），不是简单的 RGB 平均值——
/// 后者会把纯蓝算得很亮，判断「背景是深是浅」时经常翻车。
/// </remarks>
internal static class ColorMath
{
    /// <summary>把 0~255 的 sRGB 通道转成线性光强。</summary>
    public static double ToLinear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    /// <summary>相对亮度，0（纯黑）到 1（纯白）。</summary>
    public static double RelativeLuminance(Color color) =>
        0.2126 * ToLinear(color.R) + 0.7152 * ToLinear(color.G) + 0.0722 * ToLinear(color.B);

    /// <summary>两色的对比度，1（完全相同）到 21（黑白）。</summary>
    public static double ContrastRatio(Color a, Color b)
    {
        var x = RelativeLuminance(a);
        var y = RelativeLuminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>把 <paramref name="top"/> 按自身 alpha 叠到 <paramref name="bottom"/> 上。</summary>
    public static Color Over(Color top, Color bottom)
    {
        var a = top.A / 255.0;
        if (a >= 1)
        {
            return Color.FromRgb(top.R, top.G, top.B);
        }

        return Color.FromRgb(
            (byte)Math.Round(top.R * a + bottom.R * (1 - a)),
            (byte)Math.Round(top.G * a + bottom.G * (1 - a)),
            (byte)Math.Round(top.B * a + bottom.B * (1 - a)));
    }

    /// <summary>线性插值。<paramref name="t"/> 为 0 得 a，为 1 得 b。</summary>
    public static Color Lerp(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb(
            (byte)Math.Round(a.A + (b.A - a.A) * t),
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    /// <summary>把颜色往黑（<paramref name="darker"/>）或白推，<paramref name="amount"/> 为 0~1。</summary>
    public static Color Toward(Color color, bool darker, double amount) =>
        Lerp(color, darker ? Colors.Black : Colors.White, amount);

    /// <summary>HSL 饱和度。0 是灰阶，1 是纯色。用来判断某个颜色「是不是有语义的彩色」。</summary>
    public static double Saturation(Color color)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        if (max - min < 1e-6)
        {
            return 0;
        }

        var l = (max + min) / 2;
        return l > 0.5 ? (max - min) / (2 - max - min) : (max - min) / (max + min);
    }

    /// <summary>亮度值（0~1）转成同亮度的灰。</summary>
    public static Color Gray(double brightness)
    {
        var v = (byte)Math.Round(Math.Clamp(brightness, 0, 1) * 255);
        return Color.FromRgb(v, v, v);
    }

    public static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>解析 <c>#RRGGBB</c> / <c>#AARRGGBB</c>，失败返回 <paramref name="fallback"/>。</summary>
    public static Color Parse(string? text, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return fallback;
        }

        try
        {
            return Color.Parse(text.Trim());
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}
