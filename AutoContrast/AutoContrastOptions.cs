using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassIsland.AutoContrast;

/// <summary>深浅策略。</summary>
public enum ContrastMode
{
    /// <summary>跟着背景走：背景亮就深色字，背景暗就浅色字。</summary>
    Auto = 0,

    /// <summary>一律深色字，不管背景。</summary>
    ForceDarkText = 1,

    /// <summary>一律浅色字，不管背景。</summary>
    ForceLightText = 2
}

/// <summary>
/// 自适应深浅的可调参数。全局单例，设置页直接绑这上面。
/// </summary>
public partial class AutoContrastOptions : ObservableObject
{
    public static AutoContrastOptions Current { get; private set; } = new();

    private static string? _configPath;

    #region 开关与范围

    [ObservableProperty] private bool _isEnabled = true;

    [ObservableProperty] private bool _affectNotifications = true;

    /// <summary>设置窗口默认不处理，否则用户调参数时界面会跟着背景乱跳。</summary>
    [ObservableProperty] private bool _affectSettingsWindow;

    #endregion

    #region 判定

    [ObservableProperty] private ContrastMode _mode = ContrastMode.Auto;

    /// <summary>亮暗分界线。背景相对亮度高于它就切深色字。0.25 附近是中灰。</summary>
    [ObservableProperty] private double _threshold = 0.25;

    /// <summary>
    /// 主界面背景半透明时，透出来的桌面壁纸大概多亮。0 全黑，1 全白。
    /// </summary>
    /// <remarks>
    /// 插件读不到桌面壁纸（Avalonia 没有截屏接口），只能按这个估计值参与混合。
    /// 背景不透明度拉到 1 时这一项完全不起作用。
    /// </remarks>
    [ObservableProperty] private double _wallpaperBrightness = 0.5;

    /// <summary>最低对比度。低于这个值就换另一边，或者把颜色继续推远。4.5 是 WCAG AA。</summary>
    [ObservableProperty] private double _minContrast = 4.5;

    #endregion

    #region 配色

    // 两个 Color 都靠 JsonOptions 里注册的 ColorJsonConverter 存成 #RRGGBB。
    [ObservableProperty] private Color _darkTextColor = Color.Parse("#17171A");

    [ObservableProperty] private Color _lightTextColor = Color.Parse("#F5F5F7");

    /// <summary>保留本身就有颜色的文字（红黄绿这类语义色），不强行刷成黑白。</summary>
    [ObservableProperty] private bool _preserveAccentColors = true;

    /// <summary>保留原来的半透明度。关闭后所有文字都会变成完全不透明。</summary>
    [ObservableProperty] private bool _preserveAlpha = true;

    #endregion

    #region 过渡

    /// <summary>深浅切换的过渡时长（毫秒）。0 为瞬间切换。</summary>
    [ObservableProperty] private double _transitionMilliseconds = 240;

    #endregion

    partial void OnIsEnabledChanged(bool value) => Changed();

    partial void OnAffectNotificationsChanged(bool value) => Changed();

    partial void OnAffectSettingsWindowChanged(bool value) => Changed();

    partial void OnModeChanged(ContrastMode value) => Changed();

    partial void OnThresholdChanged(double value) => Changed();

    partial void OnWallpaperBrightnessChanged(double value) => Changed();

    partial void OnMinContrastChanged(double value) => Changed();

    partial void OnDarkTextColorChanged(Color value) => Changed();

    partial void OnLightTextColorChanged(Color value) => Changed();

    partial void OnPreserveAccentColorsChanged(bool value) => Changed();

    partial void OnPreserveAlphaChanged(bool value) => Changed();

    partial void OnTransitionMillisecondsChanged(double value) => Changed();

    private void Changed()
    {
        AutoContrastService.NotifyOptionsChanged();
        Save();
    }

    public void Reset()
    {
        IsEnabled = true;
        AffectNotifications = true;
        AffectSettingsWindow = false;
        Mode = ContrastMode.Auto;
        Threshold = 0.25;
        WallpaperBrightness = 0.5;
        MinContrast = 4.5;
        DarkTextColor = Color.Parse("#17171A");
        LightTextColor = Color.Parse("#F5F5F7");
        PreserveAccentColors = true;
        PreserveAlpha = true;
        TransitionMilliseconds = 240;
    }

    #region 读写

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new ColorJsonConverter() }
    };

    public static void Initialize(string pluginConfigFolder)
    {
        _configPath = Path.Combine(pluginConfigFolder, "options.json");
        try
        {
            if (File.Exists(_configPath) &&
                JsonSerializer.Deserialize<AutoContrastOptions>(File.ReadAllText(_configPath), JsonOptions) is
                    { } loaded)
            {
                Current = loaded;
            }
        }
        catch (Exception)
        {
            // 配置坏了就用默认值。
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
            // 存不上就算了。
        }
    }

    #endregion
}

/// <summary>把 Avalonia 的 <see cref="Color"/> 存成 <c>#RRGGBB</c>，比序列化一堆 byte 好读。</summary>
internal sealed class ColorJsonConverter : JsonConverter<Color>
{
    public override Color Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        ColorMath.Parse(reader.GetString(), Colors.Gray);

    public override void Write(Utf8JsonWriter writer, Color value, JsonSerializerOptions options) =>
        writer.WriteStringValue(ColorMath.ToHex(value));
}
