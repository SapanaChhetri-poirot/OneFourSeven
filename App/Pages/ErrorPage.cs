namespace SnookerHouse.Pages;

/// <summary>What went wrong on this device, for the developer. Opened by tapping the version 5 times.</summary>
public class ErrorPage : BasePage
{
    readonly CollectionView rows = new() { EmptyView = "No errors.", ItemTemplate = new DataTemplate(() => new RowView()) };

    public ErrorPage()
    {
        Title = "Error log";
        Button send = new() { Text = "Send to developer" }, clear = new() { Text = "Clear" };
        send.Clicked += async (_, _) => await Give($"one-four-seven-errors-{DateTime.Now:yyyy-MM-dd-HHmm}.txt", file => File.WriteAllText(file, string.Join("\n\n", App.Errors.Read().Prepend(App.About))));
        clear.Clicked += async (_, _) => { if (await DisplayAlertAsync("Clear the error log?", "This can't be undone.", "Clear", "Back")) Try(App.Errors.Clear); };
        var grid = new Grid { Padding = 12, RowSpacing = 10, ColumnSpacing = 10, RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        grid.Add(send);
        grid.Add(clear, 1);
        grid.Add(rows, 0, 1);
        Grid.SetColumnSpan(rows, 2);
        Content = grid;
    }

    protected override void Refresh() => rows.ItemsSource = App.Errors.Read().Select(e => e.Split('\n', 2)).Select(e => new Row(e[0].Trim(), e.Length > 1 ? Short(e[1]) : "")).ToList();

    static string Short(string text) => text.Length > 600 ? $"{text[..600]}…" : text;
}
