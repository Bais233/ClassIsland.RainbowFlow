using System;
using Avalonia.Media;

namespace ClassIsland.AutoContrast;

/// <summary>一次判定的结果。</summary>
internal readonly record struct ContrastDecision
{
    /// <summary>最终给文字用的颜色。</summary>
    public Color Foreground { get; init; }

    /// <summary>是否选了深色文字。</summary>
    public bool UseDarkText { get; init; }

    /// <summary>该颜色与背景的对比度。</summary>
    public double Contrast { get; init; }

    /// <summary>背景亮度。</summary>
    public double Brightness { get; init; }

    /// <summary>为了够对比度，色值被推远了多少（0 表示没动）。</summary>
    public double Adjusted { get; init; }
}

/// <summary>
/// 把「背景是什么颜色」翻译成「文字该用什么颜色」。
/// </summary>
/// <remarks>
/// 单靠一个亮度阈值切深/浅，遇到中灰背景会切出一个对比度只有 3:1 的字。
/// 所以这里多一层：先按阈值选方向，再用 WCAG 对比度校验，
/// 不达标就把颜色朝纯黑/纯白推，推到头还不够就换另一边。
/// </remarks>
internal static class ContrastResolver
{
    public static ContrastDecision Resolve(Color surface, AutoContrastOptions options)
    {
        var brightness = ColorMath.RelativeLuminance(surface);

        var useDark = options.Mode switch
        {
            ContrastMode.ForceDarkText => true,
            ContrastMode.ForceLightText => false,
            _ => brightness > options.Threshold
        };

        var preferred = useDark ? options.DarkTextColor : options.LightTextColor;
        var opposite = useDark ? options.LightTextColor : options.DarkTextColor;

        var (foreground, adjusted) = EnsureContrast(preferred, surface, options.MinContrast, useDark);
        var contrast = ColorMath.ContrastRatio(foreground, surface);

        // 推到头还是不达标，说明这个方向本来就不合适（比如阈值调得太偏），换另一边。
        var oppositeContrast = ColorMath.ContrastRatio(opposite, surface);
        if (contrast < options.MinContrast && oppositeContrast > contrast)
        {
            useDark = !useDark;
            (foreground, adjusted) = EnsureContrast(opposite, surface, options.MinContrast, useDark);
            contrast = ColorMath.ContrastRatio(foreground, surface);
        }

        return new ContrastDecision
        {
            Foreground = foreground,
            UseDarkText = useDark,
            Contrast = contrast,
            Brightness = brightness,
            Adjusted = adjusted
        };
    }

    /// <summary>
    /// 让 <paramref name="foreground"/> 与背景的对比度至少达到 <paramref name="target"/>。
    /// </summary>
    /// <returns>调整后的颜色，以及朝目标方向推了多少（0~1）。</returns>
    private static (Color Color, double Adjusted) EnsureContrast(
        Color foreground, Color background, double target, bool darker)
    {
        if (ColorMath.ContrastRatio(foreground, background) >= target)
        {
            return (foreground, 0);
        }

        const int steps = 20;
        for (var i = 1; i <= steps; i++)
        {
            var amount = i / (double)steps;
            var candidate = ColorMath.Toward(foreground, darker, amount);
            if (ColorMath.ContrastRatio(candidate, background) >= target)
            {
                return (candidate, amount);
            }
        }

        return (darker ? Colors.Black : Colors.White, 1);
    }
}
