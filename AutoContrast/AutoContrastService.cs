using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core;

namespace ClassIsland.AutoContrast;

/// <summary>
/// 按背景明暗自动给主界面文字换深浅的服务。
/// </summary>
/// <remarks>
/// <para>
/// 注入方式与渐变流光一致：走视觉树，用 <see cref="AvaloniaObject.SetCurrentValue{T}"/> 覆盖前景色，
/// 不用主题样式——主界面里大量文字是 <c>Foreground="{Binding ...}"</c> 直接设的，样式压不过。
/// </para>
/// <para>
/// 相比渐变流光多了两件事：
/// </para>
/// <list type="number">
/// <item>颜色不是固定的，每秒重新探一次背景亮度，背景一变文字跟着变；</item>
/// <item>要吃掉原来的半透明度。主界面有些文字是 5% 透明的淡出态，统一刷成不透明会糊成一片，
/// 所以画刷按 alpha 分桶，每个桶一个实例。</item>
/// </list>
/// </remarks>
public sealed class AutoContrastService : IDisposable
{
    private static AutoContrastService? s_instance;

    /// <summary>已注入的控件 → 它原来的前景色。弱引用表，不阻止控件被回收。</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, OriginalBrush> _injected = new();

    private readonly List<WeakReference<Control>> _tracked = [];

    /// <summary>按 alpha 分的画刷桶。主界面文字的 alpha 通常只有一两种，这里最多也就几个。</summary>
    private readonly Dictionary<byte, SolidColorBrush> _brushes = [];

    private readonly DispatcherTimer _scanTimer;
    private readonly DispatcherTimer _transitionTimer;
    private readonly Stopwatch _transitionClock = new();

    private Color _current = Color.Parse("#F5F5F7");
    private Color _from = Color.Parse("#F5F5F7");
    private Color _target = Color.Parse("#F5F5F7");
    private double _duration;

    private int _tick;
    private bool _isDisposed;

    /// <summary>最近一次探测到的背景，设置页拿来显示诊断信息。</summary>
    internal static BackgroundReading LastReading { get; private set; } = BackgroundReading.Empty;

    /// <summary>最近一次判定结果。</summary>
    internal static ContrastDecision LastDecision { get; private set; }

    public static void Start()
    {
        s_instance?.Dispose();
        s_instance = new AutoContrastService();
    }

    public static void Shutdown()
    {
        s_instance?.Dispose();
        s_instance = null;
    }

    public static void NotifyOptionsChanged()
    {
        var instance = s_instance;
        if (instance is null)
        {
            return;
        }

        instance._tick = 0;
        instance.SafeReconcile();
    }

    private AutoContrastService()
    {
        _scanTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _scanTimer.Tick += (_, _) => SafeReconcile();

        _transitionTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _transitionTimer.Tick += (_, _) => OnTransitionTick();

        _scanTimer.Start();
        SafeReconcile();
    }

    /// <summary>任何异常都不能冒回宿主的渲染循环——最坏情况就是文字颜色不跟着变。</summary>
    private void SafeReconcile()
    {
        try
        {
            Reconcile();
        }
        catch (Exception)
        {
            // 下一轮再试。
        }
    }

    private void Reconcile()
    {
        if (_isDisposed)
        {
            return;
        }

        var options = AutoContrastOptions.Current;

        if (!options.IsEnabled)
        {
            if (_transitionTimer.IsEnabled)
            {
                _transitionTimer.Stop();
            }

            RestoreAll();
            return;
        }

        // 背景是低频变化，一秒探一次足够；注入补扫还得 250ms 跑，组件刷新比背景勤。
        if (_tick++ % 4 == 0)
        {
            ProbeBackground(options);
        }

        foreach (var window in GetTargetWindows())
        {
            InjectInto(window);
        }

        TrimDeadReferences();
    }

    /// <summary>探一次主界面背景，换算出新的文字颜色并开始过渡。</summary>
    private void ProbeBackground(AutoContrastOptions options)
    {
        var main = AppBase.Current?.MainWindow;
        if (main is not { IsVisible: true })
        {
            return;
        }

        var reading = BackgroundProbe.Probe(main, options.WallpaperBrightness);
        var decision = ContrastResolver.Resolve(reading.Surface, options);

        LastReading = reading;
        LastDecision = decision;

        MoveTo(decision.Foreground);
    }

    /// <summary>按范围开关挑出要处理的窗口。</summary>
    private IEnumerable<Visual> GetTargetWindows()
    {
        var options = AutoContrastOptions.Current;
        var lifetime = AppBase.Current?.DesktopLifetime;
        if (lifetime is null)
        {
            yield break;
        }

        var mainWindow = AppBase.Current?.MainWindow;

        foreach (var window in lifetime.Windows)
        {
            if (window is null || !window.IsVisible)
            {
                continue;
            }

            if (ReferenceEquals(window, mainWindow))
            {
                yield return window;
                continue;
            }

            if (IsNotificationWindow(window) && options.AffectNotifications)
            {
                yield return window;
                continue;
            }

            if (options.AffectSettingsWindow)
            {
                yield return window;
            }
        }
    }

    private static bool IsNotificationWindow(Window window)
    {
        var name = window.GetType().Name;
        return name.Contains("Notification", StringComparison.OrdinalIgnoreCase)
               || name.Contains("Reminder", StringComparison.OrdinalIgnoreCase);
    }

    private void InjectInto(Visual root)
    {
        foreach (var control in root.GetVisualDescendants())
        {
            try
            {
                if (control is TextBlock textBlock)
                {
                    Apply(textBlock, TextBlock.ForegroundProperty);
                }
                else if (control is TextPresenter presenter)
                {
                    // TextBox 里的文字，不是 TextBlock 子类，得单独处理。
                    Apply(presenter, TextElement.ForegroundProperty);
                }
            }
            catch (Exception)
            {
                // 单个控件不合作就跳过，别中断整棵树。
            }
        }
    }

    private void Apply<T>(T control, AvaloniaProperty<IBrush?> property) where T : Control
    {
        if (_injected.TryGetValue(control, out _))
        {
            return;
        }

        if (control is TextBlock { Text.Length: 0 })
        {
            return;
        }

        var options = AutoContrastOptions.Current;
        var original = control.GetValue(property) as IBrush;

        var alpha = (byte)255;

        if (original is ISolidColorBrush solid)
        {
            // 完全透明的文字改了也看不见，白白占一份记账。
            if (solid.Color.A == 0)
            {
                return;
            }

            // 红黄绿这类语义色不碰，否则课表标签、错误提示会被刷成一片黑白。
            if (options.PreserveAccentColors && ColorMath.Saturation(solid.Color) > 0.35)
            {
                return;
            }

            if (options.PreserveAlpha)
            {
                alpha = solid.Color.A;
            }
        }
        else if (original is not null)
        {
            // 渐变等特殊画刷（例如渐变流光插件已经染过）一律让位。
            return;
        }

        _injected.Add(control, new OriginalBrush(property, original));
        _tracked.Add(new WeakReference<Control>(control));

        // SetCurrentValue 保留原绑定，关闭时宿主还能照常改这个前景色。
        control.SetCurrentValue(property, BrushFor(alpha));
    }

    /// <summary>取某个 alpha 对应的画刷。同一个桶里的控件共享一个实例，切色时只改一次颜色。</summary>
    private SolidColorBrush BrushFor(byte alpha)
    {
        if (_brushes.TryGetValue(alpha, out var brush))
        {
            return brush;
        }

        brush = new SolidColorBrush(Color.FromArgb(alpha, _current.R, _current.G, _current.B));
        _brushes[alpha] = brush;
        return brush;
    }

    #region 过渡

    /// <summary>把显示色平滑挪到 <paramref name="target"/>。</summary>
    private void MoveTo(Color target)
    {
        if (_target == target && _current == target)
        {
            return;
        }

        _target = target;

        var ms = AutoContrastOptions.Current.TransitionMilliseconds;
        if (ms <= 1 || _current == target)
        {
            _transitionTimer.Stop();
            ApplyColor(target);
            return;
        }

        _from = _current;
        _duration = ms;
        _transitionClock.Restart();
        _transitionTimer.Start();
    }

    private void OnTransitionTick()
    {
        var progress = _duration <= 0
            ? 1
            : Math.Clamp(_transitionClock.Elapsed.TotalMilliseconds / _duration, 0, 1);

        // ease-out：起步快、收尾稳，切换时不那么硬。
        var eased = 1 - Math.Pow(1 - progress, 3);
        ApplyColor(ColorMath.Lerp(_from, _target, eased));

        if (progress >= 1)
        {
            _transitionTimer.Stop();
        }
    }

    private void ApplyColor(Color color)
    {
        _current = color;

        foreach (var (alpha, brush) in _brushes)
        {
            brush.Color = Color.FromArgb(alpha, color.R, color.G, color.B);
        }
    }

    #endregion

    private void TrimDeadReferences()
    {
        for (var i = _tracked.Count - 1; i >= 0; i--)
        {
            if (!_tracked[i].TryGetTarget(out _))
            {
                _tracked.RemoveAt(i);
            }
        }
    }

    private void RestoreAll()
    {
        for (var i = _tracked.Count - 1; i >= 0; i--)
        {
            if (!_tracked[i].TryGetTarget(out var control))
            {
                _tracked.RemoveAt(i);
                continue;
            }

            if (!_injected.TryGetValue(control, out var original))
            {
                continue;
            }

            if (original.Value is { } brush)
            {
                control.SetCurrentValue(original.Property, brush);
            }
            else
            {
                control.ClearValue(original.Property);
            }
        }

        _tracked.Clear();
        _injected.Clear();
        _brushes.Clear();
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _scanTimer.Stop();
        _transitionTimer.Stop();
        RestoreAll();
    }

    private sealed record OriginalBrush(AvaloniaProperty<IBrush?> Property, IBrush? Value);
}
