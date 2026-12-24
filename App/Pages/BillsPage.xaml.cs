using SnookerHouse.Core;

namespace SnookerHouse.Pages;

/// <summary>The bills of one day, under a date heading.</summary>
public class BillDay(string name, IEnumerable<Row> rows) : List<Row>(rows)
{
    public string Name => name;
}

public partial class BillsPage : BasePage
{
    public BillsPage() => InitializeComponent();

    bool showSales;

    protected override void Refresh()
    {
        Rows.ItemsSource = Hall.Bills(Search.Text ?? "").GroupBy(b => Hall.DayOf(b.Bill.ClosedAt!.Value)).Select(g => new BillDay(DayName(g.Key), g.Select(ToRow))).ToList();
        ShowSales();
    }

    static string DayName(DateOnly day) => (Hall.CurrentDay.DayNumber - day.DayNumber) switch
    {
        0 => $"Today, {day:d MMMM}",
        1 => $"Yesterday, {day:d MMMM}",
        _ => $"{day:dddd, d MMMM yyyy}",
    };

    void ShowSales()
    {
        Eye.Source = showSales ? "eye_off.png" : "eye.png";
        SemanticProperties.SetDescription(Eye, showSales ? "Hide today's sales" : "Show today's sales");
        Collected.IsVisible = showSales;
        if (!showSales) { Sales.Text = "Rs ••••"; return; }
        var t = Hall.TodayTakings();
        Sales.Text = Rs(t.Sales);
        Collected.Text = string.Join("\n", new[]
        {
            $"Collected {Rs(t.Collected)}", string.Join(" · ", t.Methods.Select(m => $"{m.Label} {m.Text}")), t.Udharo > 0 ? $"Udharo given {Rs(t.Udharo)}" : "",
        }.Where(s => s != ""));
    }

    void OnEye(object? sender, EventArgs e) { showSales = !showSales; ShowSales(); }

    // Hide it again when leaving the screen.
    protected override void OnDisappearing() { showSales = false; base.OnDisappearing(); }

    public static Row ToRow(BillView b)
    {
        var cancelled = b.Bill.Status == BillStatus.Cancelled;
        var paid = string.Join(" + ", b.Payments.Select(p => p.Method));
        return new($"{b.Bill.Number} · {b.Bill.Place}{(b.Customer == null ? "" : $" · {b.Customer.Name}")}",
            $"{Time(b.Bill.ClosedAt)} · {(cancelled ? "Cancelled" : paid)}{(b.Bill.Discount > 0 ? $" · discount {Rs(b.Bill.Discount)}" : "")}{(b.Unpaid > 0 ? $" · {Rs(b.Unpaid)} not paid" : "")}",
            Rs(b.Total), b.Bill.Id, App.Colour(cancelled ? "Muted" : b.Unpaid > 0 ? "Amber" : "Text"));
    }

    void OnSearch(object? sender, TextChangedEventArgs e) => Refresh();

    async void OnPicked(object? sender, SelectionChangedEventArgs e)
    {
        if (Rows.SelectedItem is not Row row) return;
        Rows.SelectedItem = null;
        await Open(new BillPage(row.Id));
    }
}
