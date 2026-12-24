using SnookerHouse.Core;

namespace SnookerHouse;

public partial class App : Application
{
    /// <summary>The one place the screens get data from.</summary>
    public static Hall Hall { get; } = new(Path.Combine(FileSystem.AppDataDirectory, "hall.db"));

    public static ErrorLog Errors { get; } = new(Path.Combine(FileSystem.AppDataDirectory, "errors.txt"));
    public static string About => $"One Four Seven {AppInfo.VersionString}, {DeviceInfo.Platform} {DeviceInfo.VersionString}";

    public App()
    {
        InitializeComponent();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Errors.Add($"Crash, {About}", $"{e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => Errors.Add("In the background", e.Exception);
#if ANDROID
        Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, e) => Errors.Add($"Crash, {About}", e.Exception);
#endif
    }

    protected override Window CreateWindow(IActivationState? state)
    {
        var window = new Window(new AppShell()) { Title = "One Four Seven", Width = 1280, Height = 840 };
        window.Created += (_, _) => { if (Hall.LastSync != null) Sync.Listen(); };
        window.Resumed += (_, _) => Sync.Resume();
        window.Stopped += (_, _) => Sync.Pause();
        return window;
    }

    async void OnBack(object? sender, EventArgs e) => await Shell.Current.Navigation.PopAsync();

    public static Color Colour(string key) => (Color)Current!.Resources[key];
}
