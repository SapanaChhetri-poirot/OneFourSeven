namespace SnookerHouse.Core;

// Short is the label under a graph, where there is less room.
public record Bar(string Label, int Value, string Text, string Short = "");
public record Takings(int Sales, int Collected, int Udharo, List<Bar> Methods);

public record Report(int Sales, int BoardIncome, int ItemIncome, int Discounts, int Expenses, int Profit, int Bills, int Frames,
    int UdharoGiven, int UdharoReceived, int UdharoOwed,
    List<Bar> Graph, List<Bar> Methods, List<Bar> Boards, List<Bar> Hours, List<Bar> Weekdays, List<Bar> BestSellers, List<Bar> TopCustomers);

public partial class Hall
{
    // Play after midnight belongs to the evening before.
    static readonly TimeSpan DayStarts = TimeSpan.FromHours(4);
    public static DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(utc.ToLocalTime() - DayStarts);
    public DateOnly CurrentDay => DayOf(Now);

    static DateTime StartOf(DateOnly day) => (day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local) + DayStarts).ToUniversalTime();

    /// <summary>Today's sales, and the money that really came in, udharo paid back included.</summary>
    public Takings TodayTakings()
    {
        RequireLogin();
        var start = StartOf(CurrentDay);
        var sales = db.Table<Bill>().Where(b => b.Status == BillStatus.Paid && b.ClosedAt >= start).ToList().Sum(b => Bill(b.Id).Total);
        var payments = db.Table<Payment>().Where(p => !p.Void && p.At >= start).ToList();
        var money = payments.Where(p => p.Method != Method.Udharo).ToList();
        return new(sales, money.Sum(p => p.Amount), payments.Sum(p => p.Amount) - money.Sum(p => p.Amount), Group(money, p => p.Method, p => p.Amount, m => m.ToString(), Rs));
    }

    // Sales by hour for one day, by day up to a month, by month after that. Empty hours and days are kept.
    static List<Bar> SalesGraph(List<BillView> bills, DateOnly from, DateOnly to)
    {
        if (bills.Count == 0) return [];
        Bar Make(string label, string shorter, Func<BillView, bool> match) { var sum = bills.Where(match).Sum(b => b.Total); return new(label, sum, Rs(sum), shorter); }
        var days = to.DayNumber - from.DayNumber + 1;
        if (days == 1)
        {
            int Slot(BillView b) => HourOfDay(b.Bill.ClosedAt!.Value);
            var (first, last) = (bills.Min(Slot), bills.Max(Slot));
            return Enumerable.Range(first, last - first + 1).Select(s => Make(HourName(s), HourName(s), b => Slot(b) == s)).ToList();
        }
        if (days <= 31)
            return Enumerable.Range(0, days).Select(from.AddDays).Select(d => Make(d.ToString("ddd d MMM"), d.ToString(days <= 7 ? "ddd" : "d MMM"), b => DayOf(b.Bill.ClosedAt!.Value) == d)).ToList();
        var months = (to.Year - from.Year) * 12 + to.Month - from.Month + 1;
        return Enumerable.Range(0, months).Select(from.AddMonths).Select(m => Make(m.ToString("MMMM yyyy"), m.ToString("MMM"), b => DayOf(b.Bill.ClosedAt!.Value) is var d && d.Year == m.Year && d.Month == m.Month)).ToList();
    }

    // Hours since the day started, so 1 am comes after 11 pm.
    static int HourOfDay(DateTime utc) => (utc.ToLocalTime() - DayStarts).Hour;
    static string HourName(int slot) => new TimeOnly((slot + DayStarts.Hours) % 24, 0).ToString("h tt");

    /// <summary>Totals for a range of days, both ends included.</summary>
    public Report Report(DateOnly from, DateOnly to)
    {
        RequireAdmin();
        if (to < from) throw new HallException("The first date must come before the last one.");
        var (start, end) = (StartOf(from), StartOf(to.AddDays(1)));

        var bills = db.Table<Bill>().Where(b => b.Status == BillStatus.Paid && b.ClosedAt >= start && b.ClosedAt < end).ToList().Select(b => Bill(b.Id)).ToList();
        var repaid = db.Table<Payment>().Where(p => p.BillId == null && !p.Void && p.At >= start && p.At < end).ToList();
        var expenses = db.Table<Expense>().Where(e => e.At >= start && e.At < end).ToList();
        var lines = bills.SelectMany(b => b.Lines).ToList();
        var (frames, items) = (lines.Where(l => l.IsFrame).ToList(), lines.Where(l => !l.IsFrame).ToList());
        var sales = bills.Sum(b => b.Total);
        var customers = db.Table<Customer>().ToDictionary(c => c.Id, c => c.Name);
        int Udharo(IEnumerable<Payment> p) => p.Where(x => x.Method == Method.Udharo).Sum(x => x.Amount);

        return new(
            sales, frames.Sum(l => l.Amount), items.Sum(l => l.Amount), bills.Sum(b => b.Bill.Discount), expenses.Sum(e => e.Amount),
            // Stock counts as a cost when it is sold, so buying it isn't taken off twice.
            sales - items.Sum(l => l.Qty * l.Cost) - expenses.Where(e => e.Category != StockExpense).Sum(e => e.Amount),
            bills.Count, frames.Sum(l => l.Qty), Udharo(bills.SelectMany(b => b.Payments)), repaid.Sum(p => p.Amount), Customers().Sum(c => c.Owes),
            Graph: SalesGraph(bills, from, to),
            Methods: Group(bills.SelectMany(b => b.Payments).Concat(repaid), p => p.Method, p => p.Amount, m => m.ToString(), Rs),
            Boards: Group(frames, l => l.BoardId!, l => l.Qty, id => db.Get<Board>(id).Title, n => Many(n, "frame")),
            Hours: Group(bills.Where(b => b.Frames > 0), b => HourOfDay(b.Bill.OpenedAt), _ => 1, HourName, n => Many(n, "game"), byKey: true),
            Weekdays: Group(bills, b => DayOf(b.Bill.ClosedAt!.Value).DayOfWeek, b => b.Total, d => d.ToString(), Rs, byKey: true),
            BestSellers: Group(items, l => l.Name, l => l.Qty, n => n, n => $"{n} sold").Take(8).ToList(),
            TopCustomers: Group(bills.Where(b => b.Bill.CustomerId != null), b => b.Bill.CustomerId!, _ => 1, id => customers[id], n => Many(n, "visit")).Take(8).ToList());
    }

    static string Rs(int amount) => $"Rs {amount:N0}";

    static List<Bar> Group<T, K>(IEnumerable<T> rows, Func<T, K> key, Func<T, int> value, Func<K, string> label, Func<int, string> text, bool byKey = false)
    {
        var groups = rows.GroupBy(key).Select(g => (g.Key, Sum: g.Sum(value)));
        return (byKey ? groups.OrderBy(g => g.Key) : groups.OrderByDescending(g => g.Sum)).Select(g => new Bar(label(g.Key), g.Sum, text(g.Sum))).ToList();
    }

    /// <summary>A short, friendly summary to post or send. It has no customer names or money.</summary>
    public string ShareText(Report r, string period)
    {
        static string Top(List<Bar> bars) => bars.MaxBy(b => b.Value)?.Label ?? "-";
        return $"""
            {BusinessName}, {period}
            {Many(r.Frames, "frame")} played
            Busiest day: {Top(r.Weekdays)}
            Busiest time: around {Top(r.Hours)}
            Favourite board: {Top(r.Boards)}
            Favourite snack or drink: {Top(r.BestSellers)}
            """;
    }
}
