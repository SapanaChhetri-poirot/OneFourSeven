using Microsoft.UI.Xaml;

namespace SnookerHouse.WinUI;

public partial class App : MauiWinUIApplication
{
    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => SnookerHouse.App.Errors.Add($"Crash, {SnookerHouse.App.About}", e.Exception);
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        base.OnLaunched(args);
        // White window buttons, because the title bar is dark.
        if (Application.Windows[0].Handler?.PlatformView is Microsoft.UI.Xaml.Window w)
            w.AppWindow.TitleBar.ButtonForegroundColor = w.AppWindow.TitleBar.ButtonInactiveForegroundColor = Microsoft.UI.Colors.White;
    }
}
