using SnookerHouse.Core;

namespace SnookerHouse;

public partial class App : Application
{
    /// <summary>The one place the screens get data from.</summary>
    public static Hall Hall { get; } = new(Path.Combine(FileSystem.AppDataDirectory, "hall.db"));

    public App() => InitializeComponent();

    protected override Window CreateWindow(IActivationState? state) => new(new AppShell()) { Title = "One Four Seven", Width = 1280, Height = 840 };

    async void OnBack(object? sender, EventArgs e) => await Shell.Current.Navigation.PopAsync();

    public static Color Colour(string key) => (Color)Current!.Resources[key];
}
