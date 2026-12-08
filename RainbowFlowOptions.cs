using System;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassIsland.RainbowFlow;

/// <summary>
/// 彩虹流光的可调参数。全局单例，设置页直接绑这上面。
/// </summary>
/// <remarks>
/// 实现了 <see cref="ObservableObject"/>，所以设置页里拖滑块能立刻生效，
/// 不用重启也不用重载主题。
/// </remarks>
public partial class RainbowFlowOptions : ObservableObject
{
    /// <summary>全局实例。</summary>
    public static RainbowFlowOptions Current { get; private set; } = new();

    private static string? _configPath;

    #region 开关与范围

    /// <summary>是否启用彩虹流光。</summary>
    [ObservableProperty] private bool _isEnabled = true;

    /// <summary>是否把提醒（通知）里的文字也一起染色。</summary>
    [ObservableProperty] private bool _affectNotifications = true;

    /// <summary>是否把设置窗口里的文字也染色。默认关闭，否则设置页自己会看不清。</summary>
    [ObservableProperty] private bool _affectSettingsWindow;

    #endregion

    #region 渐变

    /// <summary>当前使用的配色预设。</summary>
    [ObservableProperty] private GradientPreset _preset = GradientPreset.Streamer;

    /// <summary>渐变沿文字铺开的圈数。1 = 整条文字正好走完一遍调色板。</summary>
    [ObservableProperty] private double _gradientSpan = 1.0;

    /// <summary>渐变流动速度（每秒平移多少遍调色板）。0 为静止。</summary>
    [ObservableProperty] private double _flowSpeed = 0.12;

    /// <summary>当前预设的调色板，引擎每帧从这里取色。</summary>
    public (double R, double G, double B)[] Palette => GradientPalettes.Get(Preset);

    /// <summary>当前预设的高光色，流光带朝它提亮。</summary>
    public (double R, double G, double B) HighlightColor => GradientPalettes.GetHighlight(Preset);

    #endregion

    #region 流光

    /// <summary>流光扫过一次的间隔（秒）。需求默认是每 1 秒一道。</summary>
    [ObservableProperty] private double _sweepInterval = 1.0;

    /// <summary>流光带的宽度（占文字宽度的比例）。</summary>
    [ObservableProperty] private double _sweepWidth = 0.16;

    /// <summary>流光亮度。0 = 关掉流光，只留渐变。</summary>
    [ObservableProperty] private double _sweepIntensity = 0.75;

    #endregion

    /// <summary>任何一项改动都要落盘，并让画刷立刻重算。</summary>
    partial void OnIsEnabledChanged(bool value) => Changed();

    partial void OnAffectNotificationsChanged(bool value) => Changed();

    partial void OnAffectSettingsWindowChanged(bool value) => Changed();

    partial void OnPresetChanged(GradientPreset value) => Changed();

    partial void OnGradientSpanChanged(double value) => Changed();

    partial void OnFlowSpeedChanged(double value) => Changed();

    partial void OnSweepIntervalChanged(double value) => Changed();

    partial void OnSweepWidthChanged(double value) => Changed();

    partial void OnSweepIntensityChanged(double value) => Changed();

    private void Changed()
    {
        RainbowFlowService.NotifyOptionsChanged();
        Save();
    }

    /// <summary>恢复全部默认值。</summary>
    public void Reset()
    {
        IsEnabled = true;
        AffectNotifications = true;
        AffectSettingsWindow = false;
        Preset = GradientPreset.Streamer;
        GradientSpan = 1.0;
        FlowSpeed = 0.12;
        SweepInterval = 1.0;
        SweepWidth = 0.16;
        SweepIntensity = 0.75;
    }

    #region 读写

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>由插件入口调用，指定配置文件位置并载入已有设置。</summary>
    public static void Initialize(string pluginConfigFolder)
    {
        _configPath = Path.Combine(pluginConfigFolder, "options.json");
        try
        {
            if (File.Exists(_configPath) &&
                JsonSerializer.Deserialize<RainbowFlowOptions>(File.ReadAllText(_configPath), JsonOptions) is
                    { } loaded)
            {
                Current = loaded;
            }
        }
        catch (Exception)
        {
            // 配置坏了就用默认值，不要因为一个 json 拦住整个插件。
        }
    }

    public void Save()
    {
        if (_configPath is null)
        {
            return;
        }

        try
        {
            var dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(_configPath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception)
        {
            // 存不上就算了，下次再存。
        }
    }

    #endregion
}
