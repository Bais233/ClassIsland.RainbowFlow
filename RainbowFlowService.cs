using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core;

namespace ClassIsland.RainbowFlow;

/// <summary>
/// 把彩虹画刷注入到主界面文字上的服务。
/// </summary>
/// <remarks>
/// <para>
/// 为什么不用主题样式：实测过，Avalonia 的 Style setter <strong>压不过</strong>显式设置的局部值。
/// 主界面组件里有不少 TextBlock 是直接写死 <c>Foreground="{Binding ...}"</c> 的
/// （倒计时、课表、天气 AQI 等级色），主题样式对它们完全无效。
/// </para>
/// <para>
/// 所以这里走视觉树遍历，逐个文字控件用 <see cref="AvaloniaObject.SetCurrentValue{T}"/> 覆盖前景色，
/// 覆盖前把原画刷记下来，关闭时原样还回去。
/// </para>
/// <para>
/// 组件会随配置切换、随课表刷新而增删，所以不能只在启动时扫一次——
/// 这里用一个低频定时器持续补扫，新出现的文字控件下一轮就会跟上。
/// </para>
/// </remarks>
public sealed class RainbowFlowService : IDisposable
{
    private static RainbowFlowService? s_instance;

    private readonly RainbowBrushEngine _engine = new();

    /// <summary>已注入的控件 → 它的原始前景色。弱引用表，不阻止控件被回收。</summary>
    private readonly ConditionalWeakTable<Control, OriginalBrush> _injected = new();

    /// <summary>已注入控件的弱引用列表，用于关闭时还原。</summary>
    private readonly List<WeakReference<Control>> _tracked = [];

    private readonly DispatcherTimer _scanTimer;

    private bool _isDisposed;

    /// <summary>由插件入口创建并启动。</summary>
    public static void Start()
    {
        s_instance?.Dispose();
        s_instance = new RainbowFlowService();
    }

    /// <summary>由插件入口在卸载时调用。</summary>
    public static void Shutdown()
    {
        s_instance?.Dispose();
        s_instance = null;
    }

    /// <summary>参数变了：重算一帧，并按新的范围开关增删注入。</summary>
    public static void NotifyOptionsChanged()
    {
        var instance = s_instance;
        if (instance is null)
        {
            return;
        }

        instance._engine.Refresh();
        instance.SafeReconcile();
    }

    private RainbowFlowService()
    {
        _scanTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            // 补扫不需要快。文字控件的增减是低频事件，250ms 足够跟手。
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _scanTimer.Tick += (_, _) => SafeReconcile();

        if (RainbowFlowOptions.Current.IsEnabled)
        {
            _engine.Start();
        }

        _scanTimer.Start();

        // 应用刚起来时主界面可能还没挂到视觉树上，先补一次，挂上之后由定时器兜住。
        Reconcile();
    }

    /// <summary>
    /// 包一层兜底：注入逻辑出任何问题都只影响染色，绝不能把异常抛回宿主的渲染循环。
    /// </summary>
    private void SafeReconcile()
    {
        try
        {
            Reconcile();
        }
        catch (Exception)
        {
            // 静默失败：下一轮补扫会再试。
        }
    }

    /// <summary>
    /// 让实际注入状态与当前设置一致：开就补扫注入，关就全部还原。
    /// </summary>
    private void Reconcile()
    {
        if (_isDisposed)
        {
            return;
        }

        var options = RainbowFlowOptions.Current;

        if (!options.IsEnabled)
        {
            if (_engine.IsRunning)
            {
                _engine.Stop();
            }

            RestoreAll();
            return;
        }

        if (!_engine.IsRunning)
        {
            _engine.Start();
        }

        foreach (var window in GetTargetWindows())
        {
            InjectInto(window);
        }

        // 一个文字控件都没染上时没必要继续改画刷：停掉动画，等下一轮补扫再说。
        if (_tracked.Count == 0)
        {
            if (_engine.IsRunning)
            {
                _engine.Stop();
            }
        }
        else if (!_engine.IsRunning)
        {
            _engine.Start();
        }
    }

    /// <summary>按范围开关挑出要处理的窗口。</summary>
    private IEnumerable<Visual> GetTargetWindows()
    {
        var options = RainbowFlowOptions.Current;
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

            var isMain = ReferenceEquals(window, mainWindow);

            // 主界面永远处理；其它窗口（提醒、设置等）看开关。
            // 设置窗口默认不染，否则用户连开关都看不清。
            if (isMain)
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

    /// <summary>粗略判断一个窗口是不是提醒窗口：按类型名认，避免引用宿主内部类型。</summary>
    private static bool IsNotificationWindow(Window window)
    {
        var name = window.GetType().Name;
        return name.Contains("Notification", StringComparison.OrdinalIgnoreCase)
               || name.Contains("Reminder", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>把画刷注入到一棵视觉树里的所有文字控件。</summary>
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
                    // TextBox 内部的文字。TextPresenter 不是 TextBlock 的子类，得单独处理。
                    // 它没有自己的 ForegroundProperty，Foreground 只是 TextElement 附加属性的 CLR 包装。
                    Apply(presenter, TextElement.ForegroundProperty);
                }
            }
            catch (Exception)
            {
                // 个别控件不合预期就跳过，不要中断整棵树的注入。
            }
        }
    }

    private void Apply<T>(T control, AvaloniaProperty<IBrush?> property) where T : Control
    {
        // 已经注入过就跳过——每轮补扫都会走到这里，不能重复记账。
        if (_injected.TryGetValue(control, out _))
        {
            return;
        }

        // 没文字的控件没必要染，省一次属性写入。
        if (control is TextBlock { Text.Length: 0 })
        {
            return;
        }

        var original = control.GetValue(property) as IBrush;

        _injected.Add(control, new OriginalBrush(property, original));
        _tracked.Add(new WeakReference<Control>(control));

        // SetCurrentValue 而不是 SetValue：这样原绑定还在，
        // 宿主之后要改这个前景色时不会因为我们占了本地值而丢绑定。
        control.SetCurrentValue(property, _engine.Brush);
    }

    /// <summary>把所有注入过的控件还原成原来的前景色。</summary>
    private void RestoreAll()
    {
        for (var i = _tracked.Count - 1; i >= 0; i--)
        {
            if (!_tracked[i].TryGetTarget(out var control))
            {
                // 控件已经被回收，从表里清掉。
                _tracked.RemoveAt(i);
                continue;
            }

            if (_injected.TryGetValue(control, out var original))
            {
                // 还回去的可能是 null（原值未设置），此时用 ClearValue 回到继承值。
                if (original.Value is { } brush)
                {
                    control.SetCurrentValue(original.Property, brush);
                }
                else
                {
                    control.ClearValue(original.Property);
                }
            }
        }

        _tracked.Clear();
        _injected.Clear();
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _scanTimer.Stop();
        RestoreAll();
        _engine.Dispose();
    }

    /// <summary>记下某个控件原本的前景色和它用的是哪个属性。</summary>
    private sealed record OriginalBrush(AvaloniaProperty<IBrush?> Property, IBrush? Value);
}
