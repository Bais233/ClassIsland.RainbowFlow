using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;

namespace ClassIsland.RainbowFlow.Views;

/// <summary>
/// 渐变流光的设置页。出现在「应用设置」左侧列表里。
/// </summary>
[SettingsPageInfo("rainbow.flow", "渐变流光", "", "")]
public partial class RainbowFlowSettingsPage : SettingsPageBase
{
    /// <summary>绑定用。滑块直接改这个全局实例，改完立刻生效。</summary>
    public RainbowFlowOptions Options => RainbowFlowOptions.Current;

    /// <summary>预设列表，给下拉框用。</summary>
    public IReadOnlyList<GradientPreset> Presets => GradientPalettes.All;

    public RainbowFlowSettingsPage()
    {
        DataContext = this;
        InitializeComponent();
        BuildPresetSelector();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// 用代码搭预设选择器：每个预设一条，带渐变色块预览。
    /// </summary>
    /// <remarks>
    /// 渐变色块需要真实的 LinearGradientBrush，XAML 里写起来啰嗦，
    /// 而且五个预设要循环生成，所以放在代码里。
    /// </remarks>
    private void BuildPresetSelector()
    {
        if (this.FindControl<StackPanel>("PresetSelector") is not { } host)
        {
            return;
        }

        host.Children.Clear();

        foreach (var preset in GradientPalettes.All)
        {
            var isSelected = preset == Options.Preset;

            var swatch = new Border
            {
                Width = 72,
                Height = 18,
                CornerRadius = new CornerRadius(4),
                VerticalAlignment = VerticalAlignment.Center,
                Background = BuildPreviewBrush(preset)
            };

            var name = new TextBlock
            {
                Text = GradientPalettes.GetDisplayName(preset),
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = isSelected ? FontWeight.SemiBold : FontWeight.Normal
            };

            var hex = new TextBlock
            {
                Text = string.Join(" → ", GradientPalettes.GetHexSwatches(preset)),
                FontSize = 11,
                Opacity = 0.6,
                VerticalAlignment = VerticalAlignment.Center
            };

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"),
                VerticalAlignment = VerticalAlignment.Center
            };

            var radio = new RadioButton
            {
                GroupName = "GradientPreset",
                IsChecked = isSelected,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            radio.IsCheckedChanged += (_, _) =>
            {
                if (radio.IsChecked == true)
                {
                    Options.Preset = preset;
                }
            };

            Grid.SetColumn(radio, 0);
            Grid.SetColumn(swatch, 1);
            Grid.SetColumn(name, 2);
            Grid.SetColumn(hex, 3);

            row.Children.Add(radio);
            row.Children.Add(swatch);
            row.Children.Add(name);
            row.Children.Add(hex);

            // name 左对齐并与色块留点间距，hex 靠右。
            name.Margin = new Thickness(10, 0, 12, 0);

            host.Children.Add(row);
        }
    }

    /// <summary>把某个预设的调色板做成一整条渐变，用作预览色块。</summary>
    private static IBrush BuildPreviewBrush(GradientPreset preset)
    {
        var palette = GradientPalettes.Get(preset);
        var stops = new GradientStops();

        // 预览要忠实反映「一条文字上铺一遍」的样子，所以按调色板原样铺开。
        for (var i = 0; i < palette.Length; i++)
        {
            var (r, g, b) = palette[i];
            stops.Add(new GradientStop(
                Color.FromRgb(
                    (byte)Math.Round(r * 255),
                    (byte)Math.Round(g * 255),
                    (byte)Math.Round(b * 255)),
                i / (double)(palette.Length - 1)));
        }

        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops = stops
        };
    }

    private void OnResetClicked(object? sender, RoutedEventArgs e)
    {
        RainbowFlowOptions.Current.Reset();
        BuildPresetSelector();
    }
}
