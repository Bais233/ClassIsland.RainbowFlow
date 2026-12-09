using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;

namespace ClassIsland.AutoContrast.Views;

/// <summary>
/// 自适应深浅的设置页。出现在「应用设置」左侧列表里。
/// </summary>
[SettingsPageInfo("auto.contrast", "自适应深浅", "\uE706", "根据背景明暗自动切换文字深浅")]
public partial class AutoContrastSettingsPage : SettingsPageBase
{
    /// <summary>绑定用。滑块直接改这个全局实例，改完立刻生效。</summary>
    public AutoContrastOptions Options => AutoContrastOptions.Current;

    private readonly DispatcherTimer _diagnosticsTimer;

    public AutoContrastSettingsPage()
    {
        DataContext = this;
        InitializeComponent();
        SyncModeRadios();

        // 诊断信息每 500ms 刷一次，够跟上背景变化，又不至于一直占着 UI 线程。
        _diagnosticsTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _diagnosticsTimer.Tick += (_, _) => RefreshDiagnostics();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RefreshDiagnostics();
        _diagnosticsTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _diagnosticsTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>把此刻的真实读数画到那张小卡片上。</summary>
    private void RefreshDiagnostics()
    {
        var reading = AutoContrastService.LastReading;
        var decision = AutoContrastService.LastDecision;

        if (this.FindControl<Border>("DiagSwatch") is not { } swatch ||
            this.FindControl<TextBlock>("DiagPreviewText") is not { } preview ||
            this.FindControl<TextBlock>("DiagHeadline") is not { } headline ||
            this.FindControl<TextBlock>("DiagDetail") is not { } detail ||
            this.FindControl<TextBlock>("DiagSource") is not { } source)
        {
            return;
        }

        swatch.Background = new SolidColorBrush(reading.Surface);
        preview.Foreground = new SolidColorBrush(decision.Foreground);

        if (reading.Source == BackgroundReading.Empty.Source)
        {
            // 插件还没跑起来（比如主界面还没挂上），别显示一堆 0。
            headline.Text = "还没开始工作";
            detail.Text = "主界面出现后这里会显示实时读数。";
            source.Text = string.Empty;
            return;
        }

        headline.Text = decision.UseDarkText ? "当前：深色文字" : "当前：浅色文字";

        var adjustNote = decision.Adjusted > 0.01
            ? $"（为凑够对比度推远了 {decision.Adjusted:P0}）"
            : string.Empty;

        detail.Text =
            $"背景 {ColorMath.ToHex(reading.Surface)} · 亮度 {reading.Brightness:F2} · " +
            $"对比度 {decision.Contrast:F1} : 1{adjustNote}";
        source.Text = $"读数来源：{reading.Source}";
    }

    private void SyncModeRadios()
    {
        if (this.FindControl<RadioButton>("ModeAuto") is { } auto)
        {
            auto.IsChecked = Options.Mode == ContrastMode.Auto;
        }

        if (this.FindControl<RadioButton>("ModeDark") is { } dark)
        {
            dark.IsChecked = Options.Mode == ContrastMode.ForceDarkText;
        }

        if (this.FindControl<RadioButton>("ModeLight") is { } light)
        {
            light.IsChecked = Options.Mode == ContrastMode.ForceLightText;
        }
    }

    private void OnModeChecked(object? sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag } && Enum.TryParse<ContrastMode>(tag, out var mode))
        {
            Options.Mode = mode;
        }
    }

    private void OnResetClicked(object? sender, RoutedEventArgs e)
    {
        AutoContrastOptions.Current.Reset();
        SyncModeRadios();
        RefreshDiagnostics();
    }
}
