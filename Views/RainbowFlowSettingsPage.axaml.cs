using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;

namespace ClassIsland.RainbowFlow.Views;

/// <summary>
/// 彩虹流光的设置页。出现在「应用设置」左侧列表里。
/// </summary>
[SettingsPageInfo("rainbow.flow", "彩虹流光", "", "")]
public partial class RainbowFlowSettingsPage : SettingsPageBase
{
    /// <summary>绑定用。滑块直接改这个全局实例，改完立刻生效。</summary>
    public RainbowFlowOptions Options => RainbowFlowOptions.Current;

    public RainbowFlowSettingsPage()
    {
        DataContext = this;
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void OnResetClicked(object? sender, RoutedEventArgs e)
    {
        RainbowFlowOptions.Current.Reset();
    }
}
