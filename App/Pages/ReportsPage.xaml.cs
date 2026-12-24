using SnookerHouse.Core;

namespace SnookerHouse.Pages;

public partial class ReportsPage : BasePage
{
    Report report = null!;
    bool settingDates;

    public ReportsPage()
    {
        InitializeComponent();
        SetDays(1);
        SizeChanged += (_, _) => Fit();
    }

    // The last so many days, today included.
    void SetDays(int days)
    {
        settingDates = true;
        To.Date = Hall.CurrentDay.ToDateTime(TimeOnly.MinValue);
        From.Date = Hall.CurrentDay.AddDays(1 - days).ToDateTime(TimeOnly.MinValue);
        settingDates = false;
    }

    void MarkSelected()
    {
        foreach (var (button, days) in new[] { (Today, 1), (Week, 7), (Month, 30) })
        {
            var selected = Day(To) == Hall.CurrentDay && Day(From) == Hall.CurrentDay.AddDays(1 - days);
            button.BackgroundColor = App.Colour(selected ? "Green" : "Raised");
            SemanticProperties.SetDescription(button, selected ? $"{button.Text}, selected" : button.Text);
        }
    }

    static DateOnly Day(DatePicker p) => DateOnly.FromDateTime(p.Date ?? DateTime.Today);

    protected override void Refresh()
    {
        MarkSelected();
        try { report = Hall.Report(Day(From), Day(To)); }
        catch (HallException e) { Graph.Clear(); Graph.Add(new Label { Text = e.Message, TextColor = App.Colour("Amber") }); Totals.Clear(); Charts.Clear(); return; }
        var days = Day(To).DayNumber - Day(From).DayNumber + 1;
        Graph.Clear();
        Graph.Add(Card($"Sales by {(days == 1 ? "hour" : days <= 31 ? "day" : "month")}", report.Graph.Count == 0 ? new Label { Text = "No sales in this time yet." } : new ColumnChart(report.Graph), LayoutOptions.Start));
        Totals.Clear();
        (string, string)[] totals =
        [
            ("Sales", Rs(report.Sales)), ("Boards", Rs(report.BoardIncome)), ("Food, drinks and more", Rs(report.ItemIncome)), ("Discounts", Rs(report.Discounts)),
            ("Expenses", Rs(report.Expenses)), ("Profit", Rs(report.Profit)), ("Frames", $"{report.Frames}"), ("Bills", $"{report.Bills}"),
            ("Udharo given", Rs(report.UdharoGiven)), ("Udharo paid back", Rs(report.UdharoReceived)), ("Udharo owed now", Rs(report.UdharoOwed)),
        ];
        foreach (var (name, value) in totals) Totals.Add(Card(name, new Label { Text = value, FontSize = 22, FontAttributes = FontAttributes.Bold }, LayoutOptions.Fill));
        Charts.Clear();
        (string, List<Bar>)[] charts =
        [
            ("Money in, and udharo", report.Methods), ("Frames by board", report.Boards), ("When games start", report.Hours),
            ("Sales by weekday", days == 1 ? [] : report.Weekdays), ("Best sellers", report.BestSellers), ("Who comes most", report.TopCustomers),
        ];
        foreach (var (name, bars) in charts.Where(c => c.Item2.Count > 0)) Charts.Add(Card(name, Chart(bars), LayoutOptions.Start));
        Fit();
    }

    // Fits as many cards per row as the screen allows.
    void Fit()
    {
        if (Width <= 0) return;
        Arrange(Totals, 160);
        Arrange(Charts, 340);
    }

    void Arrange(Grid box, double min)
    {
        var across = Math.Max(1, (int)((Width - 24) / min));
        box.ColumnDefinitions = new(Enumerable.Range(0, across).Select(_ => new ColumnDefinition(GridLength.Star)).ToArray());
        box.RowDefinitions = new(Enumerable.Range(0, (box.Count + across - 1) / across).Select(_ => new RowDefinition(GridLength.Auto)).ToArray());
        for (var i = 0; i < box.Count; i++)
        {
            box.SetColumn(box[i], i % across);
            box.SetRow(box[i], i / across);
        }
    }

    static Border Card(string title, View content, LayoutOptions height) => new()
    {
        Style = (Style)Application.Current!.Resources["Card"], Margin = 4, VerticalOptions = height,
        Content = new VerticalStackLayout { Spacing = 8, Children = { new Label { Text = title, Style = (Style)Application.Current.Resources["Small"] }, content } },
    };

    // Plain bars, each with its name and exact number.
    static VerticalStackLayout Chart(List<Bar> bars)
    {
        var max = Math.Max(1, bars.Max(b => b.Value));
        var box = new VerticalStackLayout { Spacing = 8 };
        foreach (var b in bars)
        {
            var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
            row.Add(new Label { Text = b.Label, FontSize = 14, LineBreakMode = LineBreakMode.TailTruncation });
            row.Add(new Label { Text = b.Text, FontSize = 14 }, 1);
            box.Add(row);
            box.Add(new ProgressBar { Progress = (double)Math.Max(0, b.Value) / max, ProgressColor = Color.FromArgb("#2C8A57"), BackgroundColor = Colors.Transparent, HeightRequest = 8, ScaleY = 2, Margin = new Thickness(0, -5, 0, 0) });
        }
        return box;
    }

    void OnToday(object? sender, EventArgs e) { SetDays(1); Refresh(); }
    void OnWeek(object? sender, EventArgs e) { SetDays(7); Refresh(); }
    void OnMonth(object? sender, EventArgs e) { SetDays(30); Refresh(); }
    void OnDate(object? sender, DateChangedEventArgs e) { if (!settingDates && Hall.IsAdmin) Refresh(); }

    async void OnShare(object? sender, EventArgs e)
    {
        var period = From.Date == To.Date ? $"{To.Date:d MMMM}" : $"{From.Date:d MMM} to {To.Date:d MMM}";
        await Share.RequestAsync(Hall.ShareText(report, period), "Share summary");
    }
}
