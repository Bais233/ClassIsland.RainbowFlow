using System.Reflection;
using System.Runtime.Loader;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.RainbowFlow.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClassIsland.RainbowFlow;

[PluginEntrance]
public class Plugin : PluginBase
{
    private static readonly Assembly SelfAssembly = typeof(Plugin).Assembly;

    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        // 设置页的 XAML 要靠 avares:// 解析到本程序集，先把解析回调挂上。
        EnsureAssemblyResolvable();

        // 动画参数存在插件配置目录，随插件走。
        RainbowFlowOptions.Initialize(PluginConfigFolder);

        services.AddSettingsPage<RainbowFlowSettingsPage>();

        // 注入要等主界面挂到视觉树上之后才能做，所以订阅启动完成事件。
        var app = Core.AppBase.Current;
        if (app is null)
        {
            return;
        }

        app.AppStarted += OnAppStarted;
        app.AppStopping += OnAppStopping;
    }

    private static void OnAppStarted(object? sender, System.EventArgs e)
    {
        RainbowFlowService.Start();
    }

    private static void OnAppStopping(object? sender, System.EventArgs e)
    {
        RainbowFlowService.Shutdown();
    }

    /// <summary>
    /// 让 <c>avares://ClassIsland.RainbowFlow/...</c> 能被解析到。
    /// </summary>
    /// <remarks>
    /// Avalonia 的资源加载器拿到 avares 的 authority 之后是用 <see cref="Assembly.Load(AssemblyName)"/>
    /// 去找程序集的，而这条路径走的是默认 <see cref="AssemblyLoadContext"/>；
    /// 插件却是被宿主用独立的 PluginLoadContext 加载的，默认上下文里根本没有这个程序集。
    /// 所以在默认上下文上挂一个解析回调，把本程序集交回去。
    /// </remarks>
    private static void EnsureAssemblyResolvable()
    {
        var selfName = SelfAssembly.GetName().Name;
        AssemblyLoadContext.Default.Resolving += (_, requested) =>
            requested.Name == selfName ? SelfAssembly : null;
    }
}
