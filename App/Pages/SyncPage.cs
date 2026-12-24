using SnookerHouse.Core;

namespace SnookerHouse.Pages;

/// <summary>Devices nearby, and the ones connected now. A new device can use it before anyone logs in.</summary>
public class SyncPage : BasePage
{
    readonly VerticalStackLayout list = new() { Padding = 20, Spacing = 10, MaximumWidthRequest = 560 };
    readonly IDispatcherTimer timer;
    string shown = "";

    public SyncPage()
    {
        Title = "Sync with another device";
        Content = new ScrollView { Content = list };
        timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(3);
        timer.Tick += (_, _) => { Sync.Look(); Refresh(); };
    }

    protected override void OnAppearing()
    {
        Sync.ScreenOpen = true;
        Sync.Listen();
        Sync.Look();
        Sync.Changed += Refresh;
        Refresh();
        timer.Start();
    }

    protected override void OnDisappearing()
    {
        timer.Stop();
        Sync.Changed -= Refresh;
        Sync.ScreenOpen = false;
    }

    protected override void Refresh()
    {
        var devices = Sync.Devices;
        // Only when something is different, or a button could change under a finger.
        var now = string.Join("|", devices.Select(d => $"{d.Address}{d.Name}").Concat(Sync.Connected.Select(c => c.Name)).Concat(Sync.MyAddresses).Append(Sync.Step).Append(Sync.Status));
        if (now == shown) return;
        shown = now;
        list.Clear();
        if (Sync.Step != "")
        {
            list.Add(new ActivityIndicator { IsRunning = true, Color = App.Colour("Mint") });
            list.Add(new Label { Text = Sync.Step, Style = Look("Head"), HorizontalTextAlignment = TextAlignment.Center });
            Add("Stop", Sync.GiveUp);
            return;
        }
        foreach (var (id, name) in Sync.Connected)
        {
            list.Add(new Label { Text = $"Connected to {name}", TextColor = App.Colour("Mint"), Style = Look("Head") });
            Note("Changes show on both devices within a few seconds.");
            Add("Stop", () => Sync.Stop(id));
        }
        if (Sync.Connected.Count == 0) Note(Hall.LastSync == null ? "Use this app on more than one device. Both must be on the same Wi-Fi, with this screen open on both." : $"{Sync.Status}. Tap a device to sync again.");
        list.Add(new Label { Text = "Devices nearby", Style = Look("Head"), Margin = new Thickness(0, 14, 0, 0) });
        foreach (var d in devices) Add(d.Name, async () => await Sync.Ask(d.Address), true);
        if (devices.Count == 0) list.Add(new Label { Text = "Looking…" });
        Add("Type an address instead", TypeAddress);
        Note($"This device is {DeviceInfo.Name}.{(Sync.MyAddresses.Count == 0 ? " It isn't on a network." : $" Its address is {string.Join(" or ", Sync.MyAddresses.Take(3))}.")}");
    }

    async void TypeAddress()
    {
        var typed = await DisplayPromptAsync("Address", "Type the address shown at the bottom of this screen on the other device.", "Connect", "Back", "192.168.1.20");
        if (string.IsNullOrWhiteSpace(typed)) return;
        if (Nearby.ReadAddress(typed) is { } address) await Sync.Ask(address);
        else await DisplayAlertAsync("Please check", "An address looks like 192.168.1.20.", "OK");
    }

    static Style Look(string key) => (Style)Application.Current!.Resources[key];
    void Note(string text) => list.Add(new Label { Text = text, Style = Look("Small") });

    void Add(string text, Action action, bool main = false)
    {
        var b = new Button { Text = text };
        if (main) b.Style = Look("Primary");
        b.Clicked += (_, _) => action();
        list.Add(b);
    }
}
