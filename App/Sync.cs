using System.Net;
using System.Net.Sockets;
using SnookerHouse.Core;
using SnookerHouse.Pages;

namespace SnookerHouse;

/// <summary>Finds, asks and stays connected to other devices. Nothing here starts unless someone taps Sync.</summary>
public static class Sync
{
    class Partner(string id, string name)
    {
        public string Id => id;
        public string Name { get; set; } = name;
        public IPEndPoint? Address; // null when they called us, so they call again if the connection drops
        public SyncLink? Link;      // null while the connection is lost
        public long Sure;
        public int Generation;
        public bool Leaving, Calling;
    }

    static readonly Dictionary<string, Partner> partners = [];
    static Nearby? nearby;
    static bool busy;
    static CancellationTokenSource? asking;

    static Hall Hall => App.Hall;

    /// <summary>What is happening right now, or empty.</summary>
    public static string Step { get; private set; } = "";
    /// <summary>True while the Sync screen is open. Only then can a new device join.</summary>
    public static bool ScreenOpen { get; set; }
    public static event Action? Changed;

    public static List<(string Id, string Name)> Connected => partners.Values.Where(p => p.Link != null).Select(p => (p.Id, p.Name)).ToList();
    public static List<Found> Devices => nearby?.Devices() ?? [];
    public static List<string> MyAddresses => nearby?.MyAddresses() ?? [];
    public static void Look() => nearby?.Look();

    /// <summary>"Connected to Phone", or when the last sync was.</summary>
    public static string Status => Connected is { Count: > 0 } c ? $"Connected to {string.Join(", ", c.Select(p => p.Name))}"
        : Hall.LastSync is { } l ? $"Last synced {Ago(DateTime.UtcNow - l.At)} with {l.With}" : "Never synced";

    static string Ago(TimeSpan t) => t.TotalMinutes < 1 ? "just now" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min ago"
        : t.TotalDays < 1 ? $"{Hall.Many((int)t.TotalHours, "hour")} ago" : $"{Hall.Many((int)t.TotalDays, "day")} ago";

    /// <summary>Lets other devices find this one. Not called on a device that never syncs, so it isn't asked about the network.</summary>
    public static void Listen()
    {
        if (nearby != null) return;
        try
        {
            HearBroadcasts(true);
            nearby = new(DeviceInfo.Name, c => MainThread.BeginInvokeOnMainThread(() => Answer(c)), App.Errors.Add);
        }
        catch (Exception e) when (e is SocketException) { App.Errors.Add("Starting sync", e); }
    }

    // ---- Asking and answering ----

    public static async Task Ask(IPEndPoint to)
    {
        if (busy) return;
        busy = true;
        asking = new();
        Show("Connecting…");
        SyncLink? link = null;
        string title = "Synced", message;
        try
        {
            link = await SyncLink.Connect(to, DeviceInfo.Name, asking.Token);
            message = await link.Run(Hall, new Ui(), new(true), false, Show, asking.Token);
            Keep(link, to);
        }
        catch (Exception e)
        {
            link?.Dispose();
            (title, message) = ("Not synced", asking.IsCancellationRequested ? "Stopped. Nothing was changed." : Explain(e, link?.Peer));
            if (!asking.IsCancellationRequested) App.Errors.Add("Asking to sync", e);
        }
        finally { busy = false; Show(""); }
        await Done(title, message);
    }

    /// <summary>Gives up on the device being asked.</summary>
    public static void GiveUp() => asking?.Cancel();

    static async void Answer(TcpClient call)
    {
        SyncLink? link = null;
        var ui = new Ui();
        var mine = false;
        try
        {
            link = await SyncLink.Accept(call, DeviceInfo.Name);
            var rules = new Rules(ScreenOpen, busy ? "Another sync is going on. Try again in a minute." : "", MayReturn);
            if (!busy) busy = mine = true;
            var message = await link.Run(Hall, ui, rules, false, s => { if (ui.Asked) Show(s); });
            if (mine) (busy, mine) = (false, false);
            Keep(link, null);
            Show("");
            if (ui.Asked) await Done("Synced", message);
        }
        catch (Exception e)
        {
            link?.Dispose();
            App.Errors.Add("Answering a sync", e);
            if (mine) (busy, mine) = (false, false);
            Show("");
            if (ui.Asked) await Done("Not synced", Explain(e, link?.Peer));
        }
    }

    static bool MayReturn(string id) => partners.TryGetValue(id, out var p) && !p.Leaving && p.Generation == Hall.Generation;

    static void Show(string step) { Step = step; Changed?.Invoke(); }

    // After a first copy nobody is logged in, so go to the PIN screen.
    static async Task Done(string title, string message)
    {
        Reload();
        await Shell.Current.DisplayAlertAsync(title, message, "OK");
        if (Hall.Me == null) await ToLogin();
    }

    static async Task ToLogin()
    {
        await Shell.Current.Navigation.PopToRootAsync(false);
        await Shell.Current.GoToAsync("//login");
        Reload();
    }

    static void Reload() => (Shell.Current?.CurrentPage as BasePage)?.Reload();

    static string Explain(Exception e, string? peer) => e switch
    {
        HallException => e.Message,
        OperationCanceledException when peer != null => $"{peer} didn't answer in time.",
        SocketException or IOException or OperationCanceledException =>
            $"Couldn't reach {peer ?? "the other device"}. Check that both are on the same Wi-Fi with the app open. Guest Wi-Fi may stop devices from seeing each other, and Windows may need One Four Seven allowed through its firewall.",
        _ => "Something went wrong. The details are in the error log.",
    };

    // ---- Staying connected ----

    static void Keep(SyncLink link, IPEndPoint? address)
    {
        if (!partners.TryGetValue(link.PeerId, out var p)) partners[link.PeerId] = p = new(link.PeerId, link.Peer);
        var from = link.Again ? p.Link?.Sure ?? p.Sure : link.Sure;
        p.Link?.Dispose(); // an old connection that hasn't noticed yet
        (p.Name, p.Link, p.Generation, p.Leaving) = (link.Peer, link, Hall.Generation, false);
        p.Address = address;
        Stay(p, link, from);
        Changed?.Invoke();
    }

    static async void Stay(Partner p, SyncLink link, long from)
    {
        var lost = false;
        try { await link.StayConnected(Hall, from, Arrived, () => p.Leaving); }
        catch (Exception e)
        {
            lost = true;
            if (p.Link == link && e is not (IOException or SocketException or OperationCanceledException or ObjectDisposedException)) App.Errors.Add("While connected", e);
        }
        link.Dispose();
        if (p.Link != link) return; // a newer connection took over
        (p.Link, p.Sure) = (null, link.Sure);
        if (p.Generation == Hall.Generation) Hall.Synced(p.Name, link.Heard);
        if (lost && !p.Leaving) CallAgain(p);
        else partners.Remove(p.Id);
        Changed?.Invoke();
    }

    // Changes came in: show them, and point out anything a person should check.
    static async void Arrived(Merged m)
    {
        if (!m.Changed) return;
        var loggedOut = Hall.Me == null && Shell.Current.CurrentPage is not LoginPage;
        Reload();
        if (m.Check.Count > 0) await Shell.Current.DisplayAlertAsync("Please check", string.Join("\n\n", m.Check), "OK");
        if (loggedOut) await ToLogin();
    }

    // Tries for a few minutes after the Wi-Fi drops or the phone sleeps. The other device lets it back without asking.
    static async void CallAgain(Partner p)
    {
        if (p.Address is not { } to || p.Calling) return;
        p.Calling = true;
        for (var i = 0; i < 20 && p.Link == null && !p.Leaving && partners.GetValueOrDefault(p.Id) == p && p.Generation == Hall.Generation; i++)
        {
            SyncLink? link = null;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(i < 5 ? 3 : 20));
                if (p.Link != null || p.Leaving) break;
                link = await SyncLink.Connect(to, DeviceInfo.Name);
                await link.Run(Hall, new Ui(), new(false), true);
                if (link.PeerId != p.Id) throw new HallException("Another device has this address now.");
                Keep(link, to);
                break;
            }
            catch (HallException) { link?.Dispose(); partners.Remove(p.Id); } // it was stopped or restarted there
            catch (Exception e)
            {
                link?.Dispose();
                if (e is not (IOException or SocketException or OperationCanceledException)) App.Errors.Add("Connecting again", e);
            }
        }
        p.Calling = false;
        Changed?.Invoke();
    }

    public static void Stop(string id)
    {
        if (partners.TryGetValue(id, out var p)) p.Leaving = true; // it says bye within a second
    }

    /// <summary>The app is in front again.</summary>
    public static void Resume()
    {
        if (nearby != null) HearBroadcasts(true);
        foreach (var p in partners.Values.Where(p => p.Link == null).ToList()) CallAgain(p);
    }

    public static void Pause() => HearBroadcasts(false);

    // Android drops broadcasts to save battery unless asked not to.
    static void HearBroadcasts(bool on)
    {
#if ANDROID
        if (on == multicast?.IsHeld) return;
        if (on) (multicast ??= ((Android.Net.Wifi.WifiManager?)Android.App.Application.Context.GetSystemService(Android.Content.Context.WifiService))?.CreateMulticastLock("sync"))?.Acquire();
        else multicast?.Release();
#endif
    }
#if ANDROID
    static Android.Net.Wifi.WifiManager.MulticastLock? multicast;
#endif

    class Ui : ISyncUi
    {
        public bool Asked { get; private set; }

        public async Task<bool?> ChooseGiver(string peer)
        {
            var (mine, theirs) = ($"This device ({DeviceInfo.Name})", $"The other one ({peer})");
            var answer = await Shell.Current.DisplayActionSheetAsync("Which device has the right records? The other one's records will be replaced.", "Stop", null, mine, theirs);
            return answer == mine ? true : answer == theirs ? false : null;
        }

        public Task<bool> Allow(string peer, string code, string whatHappens)
        {
            Asked = true;
            return code == ""
                ? Shell.Current.DisplayAlertAsync($"{peer} wants to sync", whatHappens, "Allow", "No")
                : Shell.Current.DisplayAlertAsync($"Does {peer} show {code}?", $"{whatHappens}\n\nGo on only if both screens show {code}.", "Yes, same code", "No, stop");
        }
    }
}
