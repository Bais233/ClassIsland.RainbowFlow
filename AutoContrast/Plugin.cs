using System.Reflection;
using System.Runtime.Loader;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.AutoContrast.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClassIsland.AutoContrast;

[PluginEntrance]
public class Plugin : PluginBase
{
    private static readonly Assembly SelfAssembly = typeof(Plugin).Assembly;

    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        // 设置页的 XAML 要靠 avares:// 解析到本程序集，先把解析回调挂上。
        EnsureAssemblyResolvable();

        AutoContrastOptions.Initialize(PluginConfigFolder);

        services.AddSettingsPage<AutoContrastSettingsPage>();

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
        AutoContrastService.Start();
    }

    private static void OnAppStopping(object? sender, System.EventArgs e)
    {
        AutoContrastService.Shutdown();
    }

    /// <summary>
    /// 让 <c>avares://ClassIsland.AutoContrast/...</c> 能被解析到。
    /// </summary>
    /// <remarks>
    /// Avalonia 找 avares 资源时走的是默认 <see cref="AssemblyLoadContext"/>，
    /// 插件却是被宿主用独立的 PluginLoadContext 加载的，默认上下文里没有这个程序集。
    /// </remarks>
    private static void EnsureAssemblyResolvable()
    {
        var selfName = SelfAssembly.GetName().Name;
        AssemblyLoadContext.Default.Resolving += (_, requested) =>
            requested.Name == selfName ? SelfAssembly : null;
    }
}
