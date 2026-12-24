namespace SnookerHouse.Pages;

/// <summary>Everything that isn't needed every minute.</summary>
public class MorePage : BasePage
{
    readonly VerticalStackLayout list = new() { Padding = 20, Spacing = 10, MaximumWidthRequest = 560 };

    public MorePage()
    {
        Shell.SetNavBarIsVisible(this, false);
        Content = new ScrollView { Content = list };
    }

    protected override void Refresh()
    {
        list.Clear();
        Head("Every day");
        Add("Close the day", () => Open(new DayPage()));
        Add("Sync with another device", () => Open(new SyncPage()));
        if (Hall.IsAdmin)
        {
            Add("Reports", () => Open(new ReportsPage()));
            Head("Your hall");
            Add("Boards, rates and staff", () => Open(new SettingsPage()));
            Add("Change log", () => Open(new ListPage("Change log", Hall.Changes().Select(l => new Row(l.What, $"{Time(l.At)} · {l.By}")))));
            Head("Your data");
            Add("Export everything for Excel", () => Give($"one-four-seven-{DateTime.Now:yyyy-MM-dd}.zip", Hall.Export));
            Add("Save a backup", () => Give($"one-four-seven-{DateTime.Now:yyyy-MM-dd-HHmm}.backup", Hall.Backup));
            Add("Restore a backup", Restore);
            Add("Clear trial records", Clear);
        }
        Head("Account");
        Add($"Log out {Hall.Me!.Name}", LogOut);
        if (showErrors) Add("Error log", () => Open(new ErrorPage()));
        var version = new Button { Text = $"Version {AppInfo.VersionString}", BackgroundColor = Colors.Transparent, TextColor = App.Colour("Muted"), FontSize = 14, FontAttributes = FontAttributes.None };
        version.Clicked += (_, _) => OnVersion();
        list.Add(version);
    }

    // Hidden, because only a developer needs it: 5 taps on the version show it until the app closes.
    static bool showErrors;
    int taps;
    DateTime lastTap;

    void OnVersion()
    {
        taps = DateTime.UtcNow - lastTap < TimeSpan.FromSeconds(2) ? taps + 1 : 1;
        lastTap = DateTime.UtcNow;
        if (taps < 5 || showErrors) return;
        showErrors = true;
        Refresh();
    }

    void Head(string text) => list.Add(new Label { Text = text, Style = (Style)Application.Current!.Resources["Small"], Margin = new Thickness(4, 10, 0, 0) });

    void Add(string text, Func<Task> action)
    {
        var b = new Button { Text = text };
        b.Clicked += async (_, _) => await action();
        list.Add(b);
    }

    async Task Restore()
    {
        if (await FilePicker.PickAsync() is not { } file) return;
        if (!await DisplayAlertAsync("Restore this backup?", $"{file.FileName} will replace everything in the app now.", "Replace", "Back")) return;
        // Android may give a file that only streams, so copy it first.
        var copy = Path.Combine(FileSystem.CacheDirectory, "restore.db");
        await using (var from = await file.OpenReadAsync())
        await using (var to = File.Create(copy)) await from.CopyToAsync(to);
        try { Hall.Restore(copy); }
        catch (Core.HallException e) { await DisplayAlertAsync("Please check", e.Message, "OK"); return; }
        await DisplayAlertAsync("Restored", "Please log in again.", "OK");
        await LogOut();
    }

    async Task Clear()
    {
        var typed = await DisplayPromptAsync("Clear trial records", $"This removes all bills, payments, customers, expenses and stock counts. Boards, items and staff stay.{(Hall.LastSync == null ? "" : " Only this device is cleared, and it stops syncing until it joins again.")} Type CLEAR to go on.", "Clear", "Back");
        if (typed == "CLEAR") Try(Hall.ClearRecords);
    }

    static async Task LogOut()
    {
        Core.Hall hall = App.Hall;
        hall.Logout();
        await Shell.Current.GoToAsync("//login");
    }
}
