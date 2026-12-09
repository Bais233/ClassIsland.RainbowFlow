using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using ClassIsland.Core.Assists;

namespace ClassIsland.AutoContrast;

/// <summary>一次背景探测的读数。</summary>
internal readonly record struct BackgroundReading
{
    /// <summary>最终看到的背景色——主界面那层半透明背景已经和壁纸估计混合过。</summary>
    public Color Surface { get; init; }

    /// <summary>主界面自己画的那层颜色（可能带 alpha）。</summary>
    public Color Layer { get; init; }

    /// <summary>那层实际的不透明度。</summary>
    public double LayerOpacity { get; init; }

    /// <summary>背景亮度，0（黑）到 1（白）。</summary>
    public double Brightness { get; init; }

    /// <summary>读数来源，直接显示在设置页里。</summary>
    public string Source { get; init; }

    public static BackgroundReading Empty => new()
    {
        Surface = Colors.Gray,
        Layer = Colors.Gray,
        LayerOpacity = 1,
        Brightness = 0.5,
        Source = "尚未探测"
    };
}

/// <summary>
/// 从主界面的视觉树里读出「文字背后到底是什么颜色」。
/// </summary>
/// <remarks>
/// <para>
/// ClassIsland 的主界面背景不是一个属性就能拿到的：它是每个 <c>MainWindowLine</c> 里那个
/// 带 <c>line-background</c> 类名的 Border 各画一层（颜色来自
/// <see cref="MainWindowStylesAssist"/> 的附加属性，不透明度来自它的 Opacity）。
/// 所以这里按面积加权采样所有这样的 Border，得到真实铺在文字下面的颜色。
/// </para>
/// <para>
/// 这些背景层通常是半透明的（默认不透明度 0.5），透出来的是桌面壁纸。Avalonia 没有截屏接口，
/// 拿不到壁纸的实际像素，只能用 <see cref="AutoContrastOptions.WallpaperBrightness"/> 的估计值
/// 参与混合。背景不透明度拉到 1 时这一项就完全不起作用了。
/// </para>
/// </remarks>
internal static class BackgroundProbe
{
    public static BackgroundReading Probe(Window window, double wallpaperBrightness)
    {
        var wallpaper = ColorMath.Gray(wallpaperBrightness);

        var sample = SampleBackgroundLayers(window) ?? SampleGlobalSetting(window) ?? SampleTheme();

        var layer = Color.FromArgb(
            (byte)Math.Round(Math.Clamp(sample.Opacity, 0, 1) * 255),
            sample.Color.R, sample.Color.G, sample.Color.B);

        var surface = ColorMath.Over(layer, wallpaper);

        var source = sample.Opacity >= 0.999
            ? sample.Source
            : $"{sample.Source} · {sample.Opacity:P0} 不透明，其余按壁纸估计";

        return new BackgroundReading
        {
            Surface = surface,
            Layer = sample.Color,
            LayerOpacity = sample.Opacity,
            Brightness = ColorMath.RelativeLuminance(surface),
            Source = source
        };
    }

    /// <summary>
    /// 采样主界面里所有背景层，按面积加权。这是最准的一路。
    /// </summary>
    private static (Color Color, double Opacity, string Source)? SampleBackgroundLayers(Window window)
    {
        double sumR = 0, sumG = 0, sumB = 0, sumWeight = 0, sumOpacity = 0;

        try
        {
            foreach (var border in window.GetVisualDescendants().OfType<Border>())
            {
                if (!border.Classes.Contains("line-background"))
                {
                    continue;
                }

                if (border.Background is not ISolidColorBrush solid)
                {
                    continue;
                }

                // 还没布局的控件面积为 0，给个 1 免得整条被丢掉。
                var area = border.Bounds.Width * border.Bounds.Height;
                if (double.IsNaN(area) || area < 1)
                {
                    area = 1;
                }

                // 背景色的 alpha 乘上 Border 自身的 Opacity（主题把 BackgroundOpacity 绑在 Opacity 上）。
                var alpha = solid.Color.A / 255.0 * Math.Clamp(border.Opacity, 0, 1);

                sumR += solid.Color.R * area;
                sumG += solid.Color.G * area;
                sumB += solid.Color.B * area;
                sumOpacity += alpha * area;
                sumWeight += area;
            }
        }
        catch (Exception)
        {
            // 视觉树正在变化时遍历可能抛异常，当作没采到。
            return null;
        }

        if (sumWeight <= 0)
        {
            return null;
        }

        return (
            Color.FromRgb(
                (byte)Math.Round(sumR / sumWeight),
                (byte)Math.Round(sumG / sumWeight),
                (byte)Math.Round(sumB / sumWeight)),
            sumOpacity / sumWeight,
            "组件背景层");
    }

    /// <summary>没有背景层时，退回主界面全局背景设置（外观页里那个背景色 + 不透明度）。</summary>
    private static (Color Color, double Opacity, string Source)? SampleGlobalSetting(Window window)
    {
        try
        {
            var root = window.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(c => c.Name == "GridRoot");

            if (root is null || !MainWindowStylesAssist.GetIsCustomBackgroundColorEnabled(root))
            {
                return null;
            }

            return (
                MainWindowStylesAssist.GetBackgroundColor(root),
                Math.Clamp(MainWindowStylesAssist.GetBackgroundOpacity(root), 0, 1),
                "全局背景设置");
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>最后兜底：直接按当前主题猜一个不透明的背景色。</summary>
    private static (Color Color, double Opacity, string Source) SampleTheme()
    {
        var isLight = Application.Current?.ActualThemeVariant == ThemeVariant.Light;
        return isLight
            ? (Color.Parse("#F3F3F3"), 1.0, "浅色主题")
            : (Color.Parse("#202020"), 1.0, "深色主题");
    }
}
