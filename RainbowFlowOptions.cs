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

    #region 彩虹

    /// <summary>色相沿文字铺开的圈数。1 = 整条文字正好走完一圈彩虹。</summary>
    [ObservableProperty] private double _rainbowSpan = 1.0;

    /// <summary>彩虹流动速度（色相每秒走多少圈）。</summary>
    [ObservableProperty] private double _hueSpeed = 0.12;

    /// <summary>饱和度。</summary>
    [ObservableProperty] private double _saturation = 0.82;

    /// <summary>明度。</summary>
    [ObservableProperty] private double _value = 1.0;

    #endregion

    #region 流光

    /// <summary>流光扫过一次的间隔（秒）。需求默认是每 1 秒一道。</summary>
    [ObservableProperty] private double _sweepInterval = 1.0;

    /// <summary>流光带的宽度（占文字宽度的比例）。</summary>
    [ObservableProperty] private double _sweepWidth = 0.16;

    /// <summary>流光亮度。0 = 关掉流光，只留彩虹。</summary>
    [ObservableProperty] private double _sweepIntensity = 0.9;

    #endregion

    /// <summary>任何一项改动都要落盘，并让画刷立刻重算。</summary>
    partial void OnIsEnabledChanged(bool value) => Changed();

    partial void OnAffectNotificationsChanged(bool value) => Changed();

    partial void OnAffectSettingsWindowChanged(bool value) => Changed();

    partial void OnRainbowSpanChanged(double value) => Changed();

    partial void OnHueSpeedChanged(double value) => Changed();

    partial void OnSaturationChanged(double value) => Changed();

    partial void OnValueChanged(double value) => Changed();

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
        RainbowSpan = 1.0;
        HueSpeed = 0.12;
        Saturation = 0.82;
        Value = 1.0;
        SweepInterval = 1.0;
        SweepWidth = 0.16;
        SweepIntensity = 0.9;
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
