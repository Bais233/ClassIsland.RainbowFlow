using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;

namespace ClassIsland.RainbowFlow;

/// <summary>
/// 彩虹流光画刷引擎。
/// </summary>
/// <remarks>
/// 全局只有<strong>一个</strong>画刷实例，主界面上所有文字共享它。
/// 每帧只改这个画刷的渐变停止点，所有文字一起重绘——文字再多，开销也是固定的。
///
/// 渐变是水平方向的（StartPoint→EndPoint 沿 x 轴），用相对坐标，
/// 所以<strong>每个文字块各自按自己的宽度铺一遍彩虹</strong>，流光也是各自扫过。
/// 这就是为什么短文字和长文字看起来都是完整的「一道光从左扫到右」。
/// </remarks>
public sealed class RainbowBrushEngine : IDisposable
{
    private readonly LinearGradientBrush _brush;
    private readonly GradientStop[] _stops;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();

    /// <summary>渐变停止点数量。越多彩虹越平滑，代价是每帧多写几个 Color。</summary>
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

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            // 约 60fps。RequestAnimationFrame 在宿主里不好挂钩，用 DispatcherTimer 足够。
            Interval = TimeSpan.FromMilliseconds(16)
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

        // x ∈ [0,1]：这个停止点在文字块里的水平位置。
        var x = Offsets[index];

        // 彩虹底色：色相沿 x 轴铺开，并随时间整体平移 —— 文字不动，颜色在流动。
        var hue = x * options.RainbowSpan + time * options.HueSpeed;
        hue -= Math.Floor(hue);

        var (r, g, b) = HsvToRgb(hue, options.Saturation, options.Value);

        // 流光：一道白色高光带，每 SweepInterval 秒从左扫到右。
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
            r += (1.0 - r) * intensity;
            g += (1.0 - g) * intensity;
            b += (1.0 - b) * intensity;
        }

        return Color.FromRgb(ToByte(r), ToByte(g), ToByte(b));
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

    /// <summary>HSV → RGB，三个分量都在 0..1。</summary>
    private static (double R, double G, double B) HsvToRgb(double h, double s, double v)
    {
        if (s <= 0)
        {
            return (v, v, v);
        }

        var sector = h * 6.0;
        var i = (int)Math.Floor(sector);
        var f = sector - i;
        var p = v * (1.0 - s);
        var q = v * (1.0 - s * f);
        var t = v * (1.0 - s * (1.0 - f));

        return (i % 6) switch
        {
            0 => (v, t, p),
            1 => (q, v, p),
            2 => (p, v, t),
            3 => (p, q, v),
            4 => (t, p, v),
            _ => (v, p, q)
        };
    }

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
