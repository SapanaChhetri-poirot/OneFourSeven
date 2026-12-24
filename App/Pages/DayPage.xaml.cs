using SnookerHouse.Core;

namespace SnookerHouse.Pages;

public partial class DayPage : BasePage
{
    readonly Dictionary<Method, Entry> counted = [];
    readonly Dictionary<Method, Label> expected = [];
    DayView day = null!;

    public DayPage()
    {
        InitializeComponent();
        var row = 0;
        foreach (var m in Enum.GetValues<Method>().Where(m => m != Method.Udharo))
        {
            Money.RowDefinitions.Add(new(GridLength.Auto));
            Money.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { new Label { Text = m.ToString() }, (expected[m] = new Label { FontSize = 14, TextColor = App.Colour("Muted") }) } }, 0, row);
            Money.Add(counted[m] = NumberBox(0), 1, row++);
            counted[m].Placeholder = "Counted";
            SemanticProperties.SetDescription(counted[m], $"{m} counted");
            counted[m].TextChanged += OnTyped;
        }
    }

    protected override void Refresh()
    {
        day = Hall.Today();
        Summary.Text = $"{Many(day.Bills, "bill")}, {Many(day.Frames, "frame")}, udharo given {Rs(day.UdharoGiven)}" + (day.OpenBills > 0 ? $"\n{Many(day.OpenBills, "bill")} still open. Finish them first." : "");
        Expenses.Text = day.Expenses.Count == 0 ? "None today." : string.Join("\n", day.Expenses.Select(e => $"{e.Category}{(e.Note == "" ? "" : $" ({e.Note})")}: {Rs(e.Amount)}, {e.Method}"));
        Update();
    }

    int Expected(MethodTotal m) => m.In - m.Out + (m.Method == Method.Cash ? Number(StartCash.Text) : 0);

    void OnTyped(object? sender, TextChangedEventArgs e) { if (day != null) Update(); }

    void Update()
    {
        // Each method on its own, so extra eSewa can't hide missing cash.
        var wrong = new List<string>();
        foreach (var m in day.Methods)
        {
            expected[m.Method].Text = $"should be {Rs(Expected(m))}";
            var gap = Number(counted[m.Method].Text) - Expected(m);
            if (gap != 0) wrong.Add($"{m.Method}: {Rs(Math.Abs(gap))} {(gap < 0 ? "short" : "over")}");
        }
        Difference.Text = wrong.Count == 0 ? "Matches" : string.Join("\n", wrong);
        Difference.TextColor = App.Colour(wrong.Count == 0 ? "Mint" : "Amber");
    }

    async void OnExpense(object? sender, EventArgs e)
    {
        // Stock is added on the Stock screen, where the quantity goes in too.
        var types = Hall.ExpenseTypes.Where(t => t != Hall.StockExpense).ToArray();
        Field type = new("What for", 0, types), note = new("Note", ""), amount = new("Amount (Rs)", 0), method = new("Paid by", 0, CustomerPage.MoneyNames);
        await Open(new FormPage("Expense", () => Hall.AddExpense(types[type.Picked], note.Text, Enum.Parse<Method>(CustomerPage.MoneyNames[method.Picked]), amount.Number), type, note, amount, method));
    }

    async void OnClose(object? sender, EventArgs e)
    {
        if (Hall.LastSync != null && Sync.Connected.Count == 0
            && await DisplayAlertAsync("Sync first?", $"{Sync.Status}. Bills and payments taken on other devices since then aren't counted here.", "Sync first", "Go on without"))
        {
            await Open(new SyncPage());
            return;
        }
        if (!await DisplayAlertAsync("Close the day?", "Today's bills can't be changed after this.", "Close", "Back")) return;
        var counts = counted.ToDictionary(c => c.Key, c => Number(c.Value.Text));
        if (!Try(() => Hall.CloseDay(Number(StartCash.Text), counts, Note.Text ?? ""))) return;
        SaveBackup();
        await DisplayAlertAsync("Day closed", "A backup was saved on this device.", "OK");
        await Navigation.PopAsync();
    }

    // One backup per close; the newest 30 are kept.
    static void SaveBackup()
    {
        var folder = Directory.CreateDirectory(Path.Combine(FileSystem.AppDataDirectory, "backups"));
        Hall.Backup(Path.Combine(folder.FullName, $"{DateTime.Now:yyyy-MM-dd-HHmmss}.backup"));
        foreach (var old in folder.GetFiles("*.backup").OrderByDescending(f => f.Name).Skip(30)) old.Delete();
    }
}
