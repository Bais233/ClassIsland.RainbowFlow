using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;

namespace ClassIsland.RainbowFlow;

/// <summary>
/// 渐变流光画刷引擎。
/// </summary>
/// <remarks>
/// 全局只有<strong>一个</strong>画刷实例，主界面上所有文字共享它。
/// 每帧只改这个画刷的渐变停止点，所有文字一起重绘——文字再多，开销也是固定的。
///
/// 渐变是水平方向的（StartPoint→EndPoint 沿 x 轴），用相对坐标，
/// 所以<strong>每个文字块各自按自己的宽度铺一遍渐变</strong>，流光也是各自扫过。
/// 这就是为什么短文字和长文字看起来都是完整的「一道光从左扫到右」。
///
/// 配色取自 Catime 的渐变预设（糖果 / 微风 / 霜 / 日落 / 流光），
/// 都是低饱和、高明度的柔和渐变，而不是全色相彩虹。
/// </remarks>
public sealed class RainbowBrushEngine : IDisposable
{
    private readonly LinearGradientBrush _brush;
    private readonly GradientStop[] _stops;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();

    /// <summary>渐变停止点数量。越多渐变越平滑，代价是每帧多写几个 Color。</summary>
    private const int StopCount = 48;

    /// <summary>停止点偏移量固定不变，只改颜色——避免每帧重建集合。</summary>
    private static readonly double[] Offsets = CreateOffsets();

    private bool _isRunning;
    private bool _isDisposed;

    public RainbowBrushEngine()
    {
        _stops = new GradientStop[StopCount];
        var collection = new GradientStops();
        for (var i = 0; i < StopCount; i++)
        {
            _stops[i] = new GradientStop(Colors.White, Offsets[i]);
            collection.Add(_stops[i]);
        }

        _brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            SpreadMethod = GradientSpreadMethod.Pad,
            GradientStops = collection
        };

        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            // 约 30fps。流光是 1 秒一个周期的慢速效果，30fps 足够看不出卡顿，
            // 但比 60fps 少一半的属性写入。
            //
            // 优先级必须是 Background，不能是 Render：Avalonia 的合成/渲染也跑在 Render 优先级，
            // 用 Render 会和渲染管线抢同一时间片，还会在渲染过程中改动它正在使用的画刷——
            // 宿主是透明窗口时，这会导致背景不绘制、文字位置错乱。
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _timer.Tick += OnTick;

        ApplyFrame(0);
    }

    /// <summary>共享的画刷实例，注入到文字上时用它。</summary>
    public IBrush Brush => _brush;

    /// <summary>引擎当前是否在跑动画。</summary>
    public bool IsRunning => _isRunning;

    /// <summary>启动动画循环。</summary>
    public void Start()
    {
        if (_isDisposed || _isRunning)
        {
            return;
        }

        _clock.Restart();
        _isRunning = true;
        _timer.Start();
    }

    /// <summary>停止动画循环。画刷会停在当前帧，不会闪回纯色。</summary>
    public void Stop()
    {
        if (!_isRunning)
        {
            return;
        }

        _isRunning = false;
        _timer.Stop();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!_isRunning)
        {
            return;
        }

        ApplyFrame(_clock.Elapsed.TotalSeconds);
    }

    /// <summary>
    /// 算出第 <paramref name="index"/> 个停止点在当前时刻的颜色。
    /// </summary>
    /// <param name="index">停止点下标。</param>
    /// <param name="time">动画已运行的秒数。</param>
    private Color ComputeColor(int index, double time)
    {
        var options = RainbowFlowOptions.Current;
        var palette = options.Palette;

        // x ∈ [0,1]：这个停止点在文字块里的水平位置。
        var x = Offsets[index];

        // 底色：沿调色板取色，并随时间整体平移 —— 文字不动，颜色在流动。
        var span = Math.Max(0.01, options.GradientSpan);
        var position = x * span + time * options.FlowSpeed;
        var (r, g, b) = SamplePalette(palette, position);

        // 流光：一道柔和高光带，每 SweepInterval 秒从左扫到右。
        var sweepPhase = time / Math.Max(0.05, options.SweepInterval);
        sweepPhase -= Math.Floor(sweepPhase);

        // 光带中心从 -Width 走到 1+Width，保证整条带子完整进出文字两端。
        var width = Math.Max(0.01, options.SweepWidth);
        var center = -width + sweepPhase * (1 + 2 * width);

        // 高斯衰减：离光带中心越近越亮。
        var distance = (x - center) / width;
        var intensity = Math.Exp(-distance * distance) * options.SweepIntensity;
        if (intensity > 0.001)
        {
            intensity = Math.Min(1.0, intensity);

            // 高光朝「该调色板里最亮的颜色」提亮，而不是一律往纯白拉。
            // 这样光带始终带着底色的色相，不会出现生硬的白条。
            var (hr, hg, hb) = options.HighlightColor;
            r += (hr - r) * intensity;
            g += (hg - g) * intensity;
            b += (hb - b) * intensity;
        }

        return Color.FromRgb(ToByte(r), ToByte(g), ToByte(b));
    }

    /// <summary>
    /// 在调色板上按位置取色，位置超出 [0,1] 时首尾相接循环。
    /// </summary>
    /// <param name="palette">调色板，各分量 0..1。</param>
    /// <param name="position">位置，任意实数，会被折回 [0,1)。</param>
    private static (double R, double G, double B) SamplePalette(
        (double R, double G, double B)[] palette, double position)
    {
        if (palette.Length == 0)
        {
            return (1, 1, 1);
        }

        if (palette.Length == 1)
        {
            return palette[0];
        }

        // 折回 [0,1)，保证首尾相接处不跳色。
        position -= Math.Floor(position);

        // 把 [0,1) 映射到调色板的各个段上，相邻两色之间线性插值。
        var scaled = position * palette.Length;
        var i = (int)Math.Floor(scaled);
        var t = scaled - i;

        var a = palette[i % palette.Length];
        var b = palette[(i + 1) % palette.Length];

        return (
            a.R + (b.R - a.R) * t,
            a.G + (b.G - a.G) * t,
            a.B + (b.B - a.B) * t);
    }

    private void ApplyFrame(double time)
    {
        for (var i = 0; i < StopCount; i++)
        {
            _stops[i].Color = ComputeColor(i, time);
        }
    }

    /// <summary>参数变了之后立刻重算一帧，不用等下一个 tick。</summary>
    public void Refresh() => ApplyFrame(_clock.IsRunning ? _clock.Elapsed.TotalSeconds : 0);

    private static double[] CreateOffsets()
    {
        var offsets = new double[StopCount];
        for (var i = 0; i < StopCount; i++)
        {
            offsets[i] = i / (double)(StopCount - 1);
        }

        return offsets;
    }

    private static byte ToByte(double value) =>
        (byte)Math.Clamp(Math.Round(value * 255.0), 0, 255);

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _timer.Tick -= OnTick;
        _timer.Stop();
    }
}
