using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassIsland.RainbowFlow;

/// <summary>
/// 渐变配色预设。
/// </summary>
/// <remarks>
/// 色值照搬 <see href="https://github.com/vladelaina/Catime">Catime</see> 的 <c>src/color/gradient.c</c>，
/// 都是低饱和、高明度的柔和渐变，不是全色相彩虹。
/// </remarks>
public enum GradientPreset
{
    /// <summary>流光：橙→粉→紫→蓝→紫→粉→橙，对称九色。</summary>
    Streamer,

    /// <summary>糖果：粉 → 天蓝。</summary>
    Candy,

    /// <summary>微风：蓝 → 绿。</summary>
    Breeze,

    /// <summary>霜：白 → 青。</summary>
    Frost,

    /// <summary>日落：橙 → 青绿。</summary>
    Sunset
}

/// <summary>
/// 预设调色板与高光色的查表。
/// </summary>
public static class GradientPalettes
{
    /// <summary>
    /// 各预设的调色板。分量 0..1，首尾相接循环。
    /// </summary>
    private static readonly Dictionary<GradientPreset, (double R, double G, double B)[]> Map = new()
    {
        // Catime 的 STREAMER_PALETTE：九色对称，流动起来首尾无缝。
        [GradientPreset.Streamer] = new[]
        {
            Hex(0xFF, 0xA7, 0x45), // #FFA745 橙
            Hex(0xFE, 0x86, 0x9F), // #FE869F 粉
            Hex(0xEF, 0x7A, 0xC8), // #EF7AC8 洋红
            Hex(0xA0, 0x83, 0xED), // #A083ED 紫
            Hex(0x43, 0xAE, 0xFF), // #43AEFF 蓝
            Hex(0xA0, 0x83, 0xED), // #A083ED 紫
            Hex(0xEF, 0x7A, 0xC8), // #EF7AC8 洋红
            Hex(0xFE, 0x86, 0x9F), // #FE869F 粉
            Hex(0xFF, 0xA7, 0x45)  // #FFA745 橙
        },

        // Catime 的 CANDY：#FF5E96 → #56C6FF
        [GradientPreset.Candy] = new[]
        {
            Hex(0xFF, 0x5E, 0x96), // #FF5E96
            Hex(0x56, 0xC6, 0xFF)  // #56C6FF
        },

        // Catime 的 BREEZE：#648CFF → #64DC78
        [GradientPreset.Breeze] = new[]
        {
            Hex(0x64, 0x8C, 0xFF), // #648CFF
            Hex(0x64, 0xDC, 0x78)  // #64DC78
        },

        // Catime 的 FROST：#FFFFFF → #00FFFF
        [GradientPreset.Frost] = new[]
        {
            Hex(0xFF, 0xFF, 0xFF), // #FFFFFF
            Hex(0x00, 0xFF, 0xFF)  // #00FFFF
        },

        // Catime 的 SUNSET：#FF9A56 → #56CCBA
        [GradientPreset.Sunset] = new[]
        {
            Hex(0xFF, 0x9A, 0x56), // #FF9A56
            Hex(0x56, 0xCC, 0xBA)  // #56CCBA
        }
    };

    /// <summary>预设的中文名，给设置页用。</summary>
    private static readonly Dictionary<GradientPreset, string> DisplayNames = new()
    {
        [GradientPreset.Streamer] = "流光",
        [GradientPreset.Candy] = "糖果",
        [GradientPreset.Breeze] = "微风",
        [GradientPreset.Frost] = "霜",
        [GradientPreset.Sunset] = "日落"
    };

    /// <summary>所有预设，按设置页里想呈现的顺序。</summary>
    public static IReadOnlyList<GradientPreset> All { get; } = new[]
    {
        GradientPreset.Streamer,
        GradientPreset.Candy,
        GradientPreset.Breeze,
        GradientPreset.Frost,
        GradientPreset.Sunset
    };

    /// <summary>取某个预设的调色板。</summary>
    public static (double R, double G, double B)[] Get(GradientPreset preset) =>
        Map.TryGetValue(preset, out var palette) ? palette : Map[GradientPreset.Streamer];

    /// <summary>取某个预设的中文名。</summary>
    public static string GetDisplayName(GradientPreset preset) =>
        DisplayNames.TryGetValue(preset, out var name) ? name : preset.ToString();

    /// <summary>
    /// 某个预设的高光色：调色板里最亮的那个颜色。
    /// </summary>
    /// <remarks>
    /// 流光带朝这个颜色提亮而不是一律往纯白拉，光带才会带着底色的色相，
    /// 不会出现生硬的白条。
    /// </remarks>
    public static (double R, double G, double B) GetHighlight(GradientPreset preset)
    {
        var palette = Get(preset);
        var best = palette[0];
        var bestLuma = Luma(best);

        foreach (var c in palette)
        {
            var luma = Luma(c);
            if (luma > bestLuma)
            {
                best = c;
                bestLuma = luma;
            }
        }

        // 再往白色提一点，保证光带真的比底色亮一截。
        const double lift = 0.35;
        return (
            best.R + (1.0 - best.R) * lift,
            best.G + (1.0 - best.G) * lift,
            best.B + (1.0 - best.B) * lift);
    }

    /// <summary>预设的十六进制色值列表，给设置页做色块预览用。</summary>
    public static IReadOnlyList<string> GetHexSwatches(GradientPreset preset) =>
        Get(preset).Select(ToHex).Distinct().ToArray();

    private static double Luma((double R, double G, double B) c) =>
        0.299 * c.R + 0.587 * c.G + 0.114 * c.B;

    private static (double R, double G, double B) Hex(byte r, byte g, byte b) =>
        (r / 255.0, g / 255.0, b / 255.0);

    private static string ToHex((double R, double G, double B) c) =>
        $"#{(int)Math.Round(c.R * 255):X2}{(int)Math.Round(c.G * 255):X2}{(int)Math.Round(c.B * 255):X2}";
}
