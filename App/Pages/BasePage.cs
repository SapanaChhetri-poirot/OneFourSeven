using SnookerHouse.Core;

namespace SnookerHouse.Pages;

/// <summary>Reloads itself whenever it is shown, and turns broken rules into messages.</summary>
public abstract class BasePage : ContentPage
{
    protected static Hall Hall => App.Hall;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (Hall.Me != null) Refresh();
    }

    protected virtual void Refresh() { }

    /// <summary>Shows changes that came from another device.</summary>
    public void Reload() { if (Hall.Me != null) Refresh(); }

    /// <summary>Opens a page as its own full screen: no tabs, and a big Back button on top.</summary>
    protected Task Open(BasePage page)
    {
        Shell.SetTabBarIsVisible(page, false);
        Shell.SetNavBarIsVisible(page, false);
        page.ControlTemplate = (ControlTemplate)Application.Current!.Resources["InnerPage"];
        return Navigation.PushAsync(page);
    }

    /// <summary>Runs an action, then reloads. Shows the reason if a rule stops it.</summary>
    protected bool Try(Action action)
    {
        try
        {
            action();
            Refresh();
            return true;
        }
        catch (HallException e)
        {
            Dispatcher.Dispatch(async () => await DisplayAlertAsync("Please check", e.Message, "OK"));
            return false;
        }
    }

    protected static string Rs(int amount) => $"Rs {amount:N0}";
    protected static string Time(DateTime? utc) => utc?.ToLocalTime().ToString("d MMM, h:mm tt") ?? "";
    protected static string Many(int n, string what) => Hall.Many(n, what);
    protected static int Number(string? text) => int.TryParse(text, out var n) ? n : 0;

    /// <summary>A number box. Tapping it selects the old number, so typing replaces it.</summary>
    public static Entry NumberBox(int start)
    {
        var box = new Entry { Text = start == 0 ? "" : $"{start}", Keyboard = Keyboard.Numeric };
        box.Focused += (_, _) => box.Dispatcher.Dispatch(() => (box.CursorPosition, box.SelectionLength) = (0, box.Text?.Length ?? 0));
        return box;
    }

    /// <summary>Asks for a reason. Null means they changed their mind.</summary>
    protected Task<string?> AskReason(string title) => DisplayPromptAsync(title, "Write the reason. It is kept in the change log.", "OK", "Back")!;

    /// <summary>Hands a file over: the share menu on Android, the Documents folder on a PC.</summary>
    protected async Task Give(string name, Action<string> write)
    {
        var onPc = DeviceInfo.Platform == DevicePlatform.WinUI;
        var folder = onPc ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "One Four Seven") : FileSystem.CacheDirectory;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        if (!Try(() => write(path))) return;
        if (onPc) await DisplayAlertAsync("Saved", path, "OK");
        else await Share.RequestAsync(new ShareFileRequest(name, new ShareFile(path)));
    }
}
